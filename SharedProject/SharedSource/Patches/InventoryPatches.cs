using Barotrauma;
using HarmonyLib;
using System.Linq;
using System.Reflection;

namespace ItemIOFramework;

/// <summary>
/// 让物品的 <see cref="ConditionStorage"/> 与其容器内容保持同步的 Harmony 补丁。
/// 这些补丁在客户端和服务端上都会生效。
/// </summary>
internal static class InventoryPatches
{
    /// <summary>
    /// 通知存储组件：有物品被放进了它的槽位里。
    /// </summary>
    /// <remarks>
    /// 所有 <c>TryPutItem</c> 重载最终都会进入 <c>PutItem</c>，因此这里也是拦截已压缩物品重放的最终入口。
    /// </remarks>
    [HarmonyPatch]
    internal static class PutItemPatch
    {
        /// <summary>
        /// 一次放入操作的补丁上下文。
        /// </summary>
        public sealed class Context
        {
            /// <summary>目标存储组件。</summary>
            public readonly ConditionStorage Target;

            /// <summary>目标库存。</summary>
            public readonly Inventory Inventory;

            /// <summary>目标槽位索引。</summary>
            public readonly int SlotIndex;

            /// <summary>本次尝试放入的物品。</summary>
            public readonly Item Item;

            /// <summary>执行操作的角色，可为 null。</summary>
            public readonly Character? User;

            /// <summary>原版调用是否要求创建库存网络事件。</summary>
            public readonly bool CreateNetworkEvent;

            public Context(ConditionStorage target, Inventory inventory, int slotIndex, Item item,
                Character? user, bool createNetworkEvent)
            {
                Target = target;
                Inventory = inventory;
                SlotIndex = slotIndex;
                Item = item;
                User = user;
                CreateNetworkEvent = createNetworkEvent;
            }
        }

        /// <summary>
        /// 定位原版库存写入方法。
        /// </summary>
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Inventory), "PutItem",
                [typeof(Item), typeof(int), typeof(Character), typeof(bool), typeof(bool), typeof(bool)]);

        /// <summary>
        /// 拦截服务端已压缩物品的重放，并为存储槽位记录上下文。
        /// </summary>
        public static bool Prefix(Inventory __instance, Character? user, int i, Item item,
            bool createNetworkEvent, out Context? __state)
        {
            __state = null;
            if (!ConditionStorageAbsorbedItems.CanPutOnServer(item)) { return false; }

            ConditionStorage? target = ConditionStorage.GetFromInventory(__instance);
            if (target != null && i == target.slotIndex)
            {
                __state = new Context(target, __instance, i, item, user, createNetworkEvent);
            }
            return true;
        }

        /// <summary>
        /// 原版方法返回后，只有物品确实进入槽位才执行存储处理。
        /// </summary>
        public static void Postfix(Context? __state)
        {
            if (__state != null && __state.Inventory.GetItemsAt(__state.SlotIndex).Contains(__state.Item))
            {
                __state.Target.OnPutItemDone(__state.User, __state.Item, __state.CreateNetworkEvent);
            }
        }
    }

    /// <summary>
    /// 通知存储组件：有物品被从它的槽位里取走了。
    /// </summary>
    [HarmonyPatch]
    internal static class RemoveItemPatch
    {
        /// <summary>
        /// 一次移除操作的补丁上下文。
        /// </summary>
        public sealed class Context
        {
            /// <summary>目标存储组件。</summary>
            public readonly ConditionStorage Target;

            /// <summary>本次尝试移除的物品。</summary>
            public readonly Item Item;

            public Context(ConditionStorage target, Item item)
            {
                Target = target;
                Item = item;
            }
        }

        /// <summary>
        /// 定位原版库存移除方法。
        /// </summary>
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Inventory), "RemoveItem", [typeof(Item)]);

        /// <summary>
        /// 记录真实移出存储槽位的物品，并跳过压缩流程的内部移除。
        /// </summary>
        public static bool Prefix(Inventory __instance, out Context? __state, Item item)
        {
            __state = null;
            // 潜艇正在卸载时不要生成替代物品。
            if (!Submarine.Unloading)
            {
                ConditionStorage? target = ConditionStorage.GetFromInventory(__instance);
                if (target != null && target.SlotContains(item))
                {
                    if (target.TryConsumeInternalRemoval(item))
                    {
                        return true;
                    }

                    target.QualityStacked = item.Quality;
                    target.ConditionStacked = item.Condition;
                    target.itemType = item.Prefab;
                    __state = new Context(target, item);
                }
            }
            return true;
        }

        /// <summary>
        /// 原版方法返回后，只有物品确实离开槽位才执行取出补偿。
        /// </summary>
        public static void Postfix(Context? __state)
        {
            if (__state != null && !__state.Target.SlotContains(__state.Item))
            {
                __state.Target.OnRemoveItemDone();
            }
        }
    }

    /// <summary>
    /// 在基类库存写入入口提前拒绝服务端已压缩物品。
    /// </summary>
    [HarmonyPatch]
    internal static class TryPutItemPatch
    {
        /// <summary>
        /// 定位指定槽位的原版 <c>TryPutItem</c> 重载。
        /// </summary>
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Inventory), "TryPutItem",
                [
                    typeof(Item), typeof(int), typeof(bool), typeof(bool), typeof(Character),
                    typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool)
                ]);

        /// <summary>
        /// 已压缩物品只能等待删除队列处理，不能再次进入任何服务端库存。
        /// </summary>
        public static bool Prefix(Item item, ref bool __result)
        {
            if (!ConditionStorageAbsorbedItems.CanPutOnServer(item))
            {
                __result = false;
                return false;
            }
            return true;
        }
    }

    /// <summary>
    /// 禁止在使用 <see cref="ConditionStorage"/> 的容器里交换物品。
    /// </summary>
    [HarmonyPatch]
    internal static class TrySwappingPatch
    {
        /// <summary>
        /// 定位原版库存交换方法。
        /// </summary>
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Inventory), "TrySwapping",
                [typeof(int), typeof(Item), typeof(Character), typeof(bool), typeof(bool), typeof(bool)]);

        /// <summary>
        /// 存储槽位只允许放入或取出，不允许通过交换绕过压缩规则。
        /// </summary>
        public static bool Prefix(Inventory __instance, Item? item, ref bool __result)
        {
            if (ConditionStorage.GetFromInventory(__instance) != null ||
                (item != null && item.ParentInventory != null && ConditionStorage.GetFromInventory(item.ParentInventory) != null))
            {
                __result = false;
                return false;
            }
            return true;
        }
    }
}
