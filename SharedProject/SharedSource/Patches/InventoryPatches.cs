using Barotrauma;
using HarmonyLib;
using System.Linq;
using System.Reflection;

namespace ItemIOFramework;

/// <summary>
/// 让物品的 <see cref="ConditionStorage"/> 与其容器内容保持同步的 Harmony 补丁。
/// 这些补丁在客户端和服务端上都会生效。
/// </summary>
/// <remarks>
/// 外层类按被补丁的原版类型分组，嵌套类对应原版的单个方法。
/// </remarks>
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

            /// <summary>
            /// 记录一次针对存储槽位的放入操作。
            /// </summary>
            /// <param name="target">目标存储组件。</param>
            /// <param name="inventory">目标库存。</param>
            /// <param name="slotIndex">目标槽位索引。</param>
            /// <param name="item">本次尝试放入的物品。</param>
            /// <param name="user">执行操作的角色，可为 null。</param>
            /// <param name="createNetworkEvent">原版调用是否要求创建库存网络事件。</param>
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
        /// <returns>原版 <c>Inventory.PutItem</c> 方法。</returns>
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Inventory), "PutItem",
                [typeof(Item), typeof(int), typeof(Character), typeof(bool), typeof(bool), typeof(bool)]);

        /// <summary>
        /// 拦截服务端已压缩物品的重放，并为存储槽位记录上下文。
        /// </summary>
        /// <param name="__instance">被写入的库存。</param>
        /// <param name="user">执行放入的角色，可为 null。</param>
        /// <param name="i">目标槽位索引。</param>
        /// <param name="item">本次尝试放入的物品。</param>
        /// <param name="createNetworkEvent">原版调用是否要求创建库存网络事件。</param>
        /// <param name="__state">供后置补丁使用的上下文；非存储槽位时为 null。</param>
        /// <returns>允许原版方法继续执行时返回 true；物品已被服务端压缩时返回 false。</returns>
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
        /// <param name="__state">前置补丁记录的上下文；非存储槽位时为 null。</param>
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

            /// <summary>
            /// 记录一次针对存储槽位的移除操作。
            /// </summary>
            /// <param name="target">目标存储组件。</param>
            /// <param name="item">本次尝试移除的物品。</param>
            public Context(ConditionStorage target, Item item)
            {
                Target = target;
                Item = item;
            }
        }

        /// <summary>
        /// 定位原版库存移除方法。
        /// </summary>
        /// <returns>原版 <c>Inventory.RemoveItem</c> 方法。</returns>
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Inventory), "RemoveItem", [typeof(Item)]);

        /// <summary>
        /// 记录真实移出存储槽位的物品，并跳过压缩流程的内部移除。
        /// </summary>
        /// <param name="__instance">被移除物品的库存。</param>
        /// <param name="__state">供后置补丁使用的上下文；不需要取出补偿时为 null。</param>
        /// <param name="item">本次尝试移除的物品。</param>
        /// <returns>始终返回 true，让原版方法继续执行。</returns>
        public static bool Prefix(Inventory __instance, out Context? __state, Item item)
        {
            __state = null;

            ConditionStorage? target = ConditionStorage.GetFromInventory(__instance);
            if (target == null || !target.SlotContains(item)) { return true; }

            // 内部移除标记必须在所有分支上消费，否则标记会一直留在组件里，
            // 让已经删除的物品无法被回收。
            if (target.TryConsumeInternalRemoval(item)) { return true; }

            // 潜艇正在卸载时不要生成替代物品。
            if (Submarine.Unloading) { return true; }

            target.QualityStacked = item.Quality;
            target.ConditionStacked = item.Condition;
            target.itemType = item.Prefab;
            __state = new Context(target, item);
            return true;
        }

        /// <summary>
        /// 原版方法返回后，只有物品确实离开槽位才执行取出补偿。
        /// </summary>
        /// <param name="__state">前置补丁记录的上下文；不需要取出补偿时为 null。</param>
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
        /// <returns>原版 <c>Inventory.TryPutItem</c> 的指定槽位重载。</returns>
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Inventory), "TryPutItem",
                [
                    typeof(Item), typeof(int), typeof(bool), typeof(bool), typeof(Character),
                    typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool)
                ]);

        /// <summary>
        /// 已压缩物品只能等待删除队列处理，不能再次进入任何服务端库存。
        /// </summary>
        /// <param name="item">本次尝试放入的物品。</param>
        /// <param name="__result">原版方法的返回值；被拒绝时置为 false。</param>
        /// <returns>允许原版方法继续执行时返回 true；物品已被服务端压缩时返回 false。</returns>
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
        /// <returns>原版 <c>Inventory.TrySwapping</c> 方法。</returns>
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Inventory), "TrySwapping",
                [typeof(int), typeof(Item), typeof(Character), typeof(bool), typeof(bool), typeof(bool)]);

        /// <summary>
        /// 存储槽位只允许放入或取出，不允许通过交换绕过压缩规则。
        /// </summary>
        /// <param name="__instance">发起交换的库存。</param>
        /// <param name="item">参与交换的物品，可为 null。</param>
        /// <param name="__result">原版方法的返回值；被拒绝时置为 false。</param>
        /// <returns>允许原版方法继续执行时返回 true；任一侧是存储槽位时返回 false。</returns>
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
