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
    [HarmonyPatch]
    internal static class PutItemPatch
    {
        public sealed class Context
        {
            public readonly ConditionStorage Target;
            public readonly Inventory Inventory;
            public readonly int SlotIndex;
            public readonly Item Item;
            public readonly Character? User;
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

        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Inventory), "PutItem",
                [typeof(Item), typeof(int), typeof(Character), typeof(bool), typeof(bool), typeof(bool)]);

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
        public sealed class Context
        {
            public readonly ConditionStorage Target;
            public readonly Item Item;

            public Context(ConditionStorage target, Item item)
            {
                Target = target;
                Item = item;
            }
        }

        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Inventory), "RemoveItem", [typeof(Item)]);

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

        public static void Postfix(Context? __state)
        {
            if (__state != null && !__state.Target.SlotContains(__state.Item))
            {
                __state.Target.OnRemoveItemDone();
            }
        }
    }

    [HarmonyPatch]
    internal static class TryPutItemPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Inventory), "TryPutItem",
                [
                    typeof(Item), typeof(int), typeof(bool), typeof(bool), typeof(Character),
                    typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool)
                ]);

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
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Inventory), "TrySwapping",
                [typeof(int), typeof(Item), typeof(Character), typeof(bool), typeof(bool), typeof(bool)]);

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
