using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Reflection;

namespace ItemIOFramework;

/// <summary>
/// 让物品的 <see cref="ConditionStorage"/> 与其容器内容保持同步的 Harmony 补丁。
/// 这些补丁在客户端和服务端上都会生效。
/// </summary>
/// <remarks>
/// 外层类按被补丁的原版类型分组，嵌套类对应原版的单个方法。
/// <br/><br/>
/// 前缀只需要把目标存储组件放进 <c>__state</c>，后置处理直接从原版方法参数里取
/// 库存、槽位和物品，避免每次库存操作都分配一个上下文对象。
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
        // 客户端正在把物品放入存储箱槽位的物品；丢弃补丁据此只做本地预测，不上报取出请求
        private static readonly HashSet<Item> placingIntoStorage = new();

        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Inventory), "PutItem",
                [typeof(Item), typeof(int), typeof(Character), typeof(bool), typeof(bool), typeof(bool)]);

        internal static bool IsPlacingIntoStorage(Item item) => placingIntoStorage.Contains(item);

        /// <summary>拦截服务端已压缩物品的重放，并为存储槽位记录目标组件。</summary>
        public static bool Prefix(Inventory __instance, int i, Item item, out ConditionStorage? __state)
        {
            __state = null;
            if (!ConditionStorageAbsorbedItems.CanPutOnServer(item)) { return false; }

            ConditionStorage? storage = ConditionStorage.GetFromInventory(__instance);
            if (storage != null && i == storage.slotIndex)
            {
                __state = storage;
                // 放入另一个箱子时由目标箱的批量请求完成搬运，不能再为来源箱子补发取出请求
                if (GameMain.NetworkMember is { IsClient: true }) { placingIntoStorage.Add(item); }
            }
            return true;
        }

        /// <summary>原版方法返回后，只有物品确实进入槽位才执行存储处理。</summary>
        public static void Postfix(Inventory __instance, int i, Item item, bool createNetworkEvent,
            ConditionStorage? __state)
        {
            placingIntoStorage.Remove(item);
            if (__state != null && __state.SlotContains(item))
            {
                __state.OnPutItemDone(item, createNetworkEvent);
            }
        }

        public static Exception? Finalizer(Item item, Exception? __exception)
        {
            placingIntoStorage.Remove(item);
            return __exception;
        }
    }

    /// <summary>通知存储组件：有物品被从它的槽位里取走了。</summary>
    [HarmonyPatch]
    internal static class RemoveItemPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Inventory), "RemoveItem", [typeof(Item)]);

        /// <summary>记录真实移出存储槽位的物品，并跳过压缩流程的内部移除。</summary>
        public static bool Prefix(Inventory __instance, out ConditionStorage? __state, Item item)
        {
            __state = null;

            ConditionStorage? storage = ConditionStorage.GetFromInventory(__instance);
            if (storage == null || !storage.SlotContains(item)) { return true; }

            // 本地取出标记必须在所有分支上消费：丢弃补丁在原版移除之前就写入了标记，
            // 下面的提前返回一旦跳过消费，标记会滞留下来，
            // 让服务端之后对同一物品的移除被误判成本地取出。
            bool shouldHandle = storage.ShouldHandleRemoval(item);

            // 内部移除标记必须在所有分支上消费，否则标记会一直留在组件里，
            // 让已经删除的物品无法被回收。
            if (storage.TryConsumeInternalRemoval(item)) { return true; }

            // 潜艇正在卸载时不要生成替代物品。
            if (Submarine.Unloading) { return true; }

            if (!shouldHandle) { return true; }

            storage.SetStackMetadata(item.Prefab, item.Quality, item.Condition);
            __state = storage;
            return true;
        }

        /// <summary>原版方法返回后，只有物品确实离开槽位才执行取出补偿。</summary>
        public static void Postfix(Item item, ConditionStorage? __state)
        {
            if (__state != null && !__state.SlotContains(item))
            {
                __state.OnRemoveItemDone();
            }
        }
    }

    /// <summary>在基类库存写入入口提前拒绝服务端已压缩物品（指定槽位重载）。</summary>
    [HarmonyPatch]
    internal static class TryPutItemPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Inventory), "TryPutItem",
                [
                    typeof(Item), typeof(int), typeof(bool), typeof(bool), typeof(Character),
                    typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool)
                ]);

        /// <summary>已压缩物品只能等待删除队列处理，不能再次进入任何服务端库存。</summary>
        public static bool Prefix(Item item, ref bool __result) => RejectAbsorbedItem(item, ref __result);
    }

    /// <summary>在基类库存写入入口提前拒绝服务端已压缩物品（自动选槽重载）。</summary>
    /// <remarks>
    /// 该重载最终也会进入 <see cref="Inventory.PutItem"/>；只在 PutItem 前缀拦截时
    /// 原版方法仍会返回 true，调用方会误以为放置成功，所以必须在这里同步设置返回值。
    /// </remarks>
    [HarmonyPatch]
    internal static class TryPutItemAutoPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Inventory), "TryPutItem",
                [
                    typeof(Item), typeof(Character), typeof(IEnumerable<InvSlotType>),
                    typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool)
                ]);

        /// <summary>已压缩物品只能等待删除队列处理，不能再次进入任何服务端库存。</summary>
        public static bool Prefix(Item item, ref bool __result) => RejectAbsorbedItem(item, ref __result);
    }

    /// <summary>计数已满的存储槽位在原版的槽位检查里直接拒绝放入。</summary>
    /// <remarks>
    /// 只拦截 <see cref="ItemInventory"/> 的重载：存储箱子用的都是物品库存，角色库存不受影响。
    /// </remarks>
    [HarmonyPatch]
    internal static class CanBePutInSlotPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(ItemInventory), "CanBePutInSlot",
                [typeof(Item), typeof(int), typeof(bool), typeof(bool)]);

        /// <summary>槽位被存满后，原版的拖放高亮、AI 和其他原版路径都会在这里得到"放不下"。</summary>
        /// <remarks>
        /// 槽位按保留数量预留代表物品，原版槽位检查通常还会多放行 1 个。
        /// 不拦的话客户端先显示放入成功，随后被服务端拒绝，物品掉到地上。
        /// </remarks>
        public static bool Prefix(ItemInventory __instance, int i, ref bool __result)
        {
            if (!IsSlotBlocked(__instance, i)) { return true; }

            __result = false;
            return false;
        }
    }

    /// <summary>计数已满的存储槽位在原版的原型查询里同样报告"放不下"。</summary>
    /// <remarks>
    /// 不拦的话生成队列、状态效果、货物摆放和制造机会挑中一个已经存满的箱子，
    /// 随后在写入时被槽位检查拒绝，物品直接落在世界里。
    /// </remarks>
    [HarmonyPatch]
    internal static class CanBePutInSlotPrefabPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(ItemInventory), "CanBePutInSlot",
                [typeof(ItemPrefab), typeof(int), typeof(float?), typeof(int?)]);

        public static bool Prefix(ItemInventory __instance, int i, ref bool __result)
        {
            if (!IsSlotBlocked(__instance, i)) { return true; }

            __result = false;
            return false;
        }
    }

    /// <summary>计数已满的存储槽位在原版的数量提示里报告 0。</summary>
    /// <remarks>
    /// 拖动物品时的数量提示走的是这个方法，不拦的话满箱仍然显示还能再放一个。
    /// </remarks>
    [HarmonyPatch]
    internal static class HowManyCanBePutPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(ItemInventory), "HowManyCanBePut",
                [typeof(ItemPrefab), typeof(int), typeof(float?), typeof(bool)]);

        public static bool Prefix(ItemInventory __instance, int i, ref int __result)
        {
            if (!IsSlotBlocked(__instance, i)) { return true; }

            __result = 0;
            return false;
        }
    }

    /// <summary>存储槽位是否已经存满到原版的查询也要报告"放不下"。</summary>
    private static bool IsSlotBlocked(ItemInventory inventory, int i)
    {
        // 读档时槽位里的实体要逐个放回，此时不能拦
        if (IsRestoringLoadedItems) { return false; }

        ConditionStorage? storage = ConditionStorage.GetFromInventory(inventory);
        return storage != null && i == storage.slotIndex && storage.IsSlotBlocked;
    }

    // 原版读档时逐个把存档里的物品放回容器；计数此时可能已经是满的。
    private static int restoringLoadedItems;

    /// <summary>原版是否正在把存档里的物品放回容器。</summary>
    private static bool IsRestoringLoadedItems => restoringLoadedItems > 0;

    /// <summary>标记原版正在把存档里的物品放回容器。</summary>
    /// <remarks>
    /// 读档时计数先恢复成满的，槽位里的实体再逐个放回；旧存档里可能存着比保留数量更多的实体。
    /// 这时拦截槽位检查会让超出的物品留在世界里，箱子总量也随之少算，
    /// 客户端的库存校正又会用强制写入兜底，两端的槽位内容会就此错开。
    /// </remarks>
    [HarmonyPatch]
    internal static class OnMapLoadedPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(ItemContainer), "OnMapLoaded");

        public static void Prefix() => restoringLoadedItems++;

        public static Exception? Finalizer(Exception? __exception)
        {
            restoringLoadedItems--;
            return __exception;
        }
    }

    /// <summary>禁止在使用 <see cref="ConditionStorage"/> 的容器里交换物品。</summary>
    [HarmonyPatch]
    internal static class TrySwappingPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Inventory), "TrySwapping",
                [typeof(int), typeof(Item), typeof(Character), typeof(bool), typeof(bool), typeof(bool)]);

        /// <summary>存储槽位只允许放入或取出；目标槽位里是存储箱时同样禁止把它换走。</summary>
        public static bool Prefix(Inventory __instance, int index, Item? item, ref bool __result)
        {
            if (ConditionStorage.GetFromInventory(__instance) != null ||
                (item != null && item.ParentInventory != null && ConditionStorage.GetFromInventory(item.ParentInventory) != null) ||
                SlotContainsStorageBox(__instance, index))
            {
                __result = false;
                return false;
            }
            return true;
        }
    }

    /// <summary>目标槽位里是否有带 <see cref="ConditionStorage"/> 的物品箱。</summary>
    private static bool SlotContainsStorageBox(Inventory inventory, int index)
    {
        foreach (Item item in inventory.GetItemsAt(index))
        {
            if (ConditionStorage.GetFromItem(item) != null) { return true; }
        }
        return false;
    }

    /// <summary>服务端已压缩的物品不能重放回库存；拒绝时同步设置方法返回值。</summary>
    private static bool RejectAbsorbedItem(Item item, ref bool __result)
    {
        if (ConditionStorageAbsorbedItems.CanPutOnServer(item)) { return true; }

        __result = false;
        return false;
    }
}
