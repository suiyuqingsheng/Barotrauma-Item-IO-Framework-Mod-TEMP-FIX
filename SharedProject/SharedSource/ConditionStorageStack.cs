using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ItemIOFramework;

/// <summary>
/// 存储组件对堆叠槽位的读写，以及放入压缩与取出补偿。
/// </summary>
/// <remarks>
/// 数量不变量：实际总量 = <see cref="ConditionStorage.currentItemCount"/> + 堆叠槽位中的实体数量。
/// 槽位里只保留若干代表物品，其余物品只计数；因此每次放入都要把超额实体压进计数，
/// 每次取出都要从计数里补回一个实体。
/// </remarks>
public partial class ConditionStorage
{
    private bool invalidSlotIndexReported;

    // 压缩流程即将移除的物品。移除补丁消费这些标记，避免把内部压缩误判为玩家取出。
    private readonly HashSet<Item> internalRemovals = [];

    /// <summary>
    /// 计算堆叠槽位必须保留的代表物品数量。
    /// </summary>
    /// <remarks>
    /// 有效堆叠上限由物品原型、容器槽位和原版协议上限共同决定；至少保留一个实体。
    /// 其余物品只计入数量，不占用槽位实体。
    /// </remarks>
    internal static int SlotPreserveCount(ItemPrefab prefab, Inventory inventory, ItemContainer container, int slot_index)
    {
        int resolved_stack_size = Math.Min(Math.Min(prefab.GetMaxStackSize(inventory), container.GetMaxStackSize(slot_index)), Inventory.MaxPossibleStackSize);
        if (resolved_stack_size <= 1)
        {
            return 1;
        }
        else
        {
            return resolved_stack_size - 1;
        }
    }

    /// <remarks>
    /// 原版槽位列表会直接返回，调用方不能在遍历期间修改它；无效槽位只报告一次错误。
    /// </remarks>
    public IReadOnlyList<Item> GetSlotItems()
    {
        ItemInventory? inventory = itemInventory;
        if (inventory == null) { return Array.Empty<Item>(); }

        if (slotIndex < 0 || slotIndex >= inventory.Capacity)
        {
            if (!invalidSlotIndexReported)
            {
                invalidSlotIndexReported = true;
                Plugin.DebugConsole.ThrowError($"ConditionStorage of {Item.Prefab.Identifier} specified index {slotIndex} out of {inventory.Capacity}!");
            }
            return Array.Empty<Item>();
        }

        // 这里拿到的是槽位本身的活动列表，不需要再复制一份
        IEnumerable<Item> slotItems = inventory.GetItemsAt(slotIndex);
        return slotItems as IReadOnlyList<Item> ?? slotItems.ToArray();
    }

    public Item? GetStackedItem()
    {
        foreach (Item item in GetSlotItems())
        {
            return item;
        }
        return null;
    }

    public bool SlotContains(Item item)
    {
        foreach (Item slotItem in GetSlotItems())
        {
            if (slotItem == item) { return true; }
        }
        return false;
    }

    public void MarkInternalRemoval(Item item) => internalRemovals.Add(item);

    /// <remarks>
    /// 标记匹配不上时可能是物品已经离开槽位，此时顺手清掉已经销毁的物品，
    /// 避免集合长期持有它们、让已删除的物品无法被回收。
    /// </remarks>
    public bool TryConsumeInternalRemoval(Item item)
    {
        if (internalRemovals.Remove(item)) { return true; }

        internalRemovals.RemoveWhere(static removedItem => removedItem.Removed);
        return false;
    }

    /// <summary>
    /// 物品成功放入堆叠槽位后更新元数据并压缩超额代表物品。
    /// </summary>
    /// <remarks>
    /// 客户端立即压缩以保持连续放入能力；服务端只压缩自己的权威库存。
    /// 空箱首次放入时，前 7 个代表物品也需要进入批量消息，否则服务端会误判数量。
    /// </remarks>
    public void OnPutItemDone(Character? user, Item? putItem = null, bool trackForNetwork = false)
    {
        if (trackForNetwork && putItem != null)
        {
            OnItemPut(putItem);
        }

        IReadOnlyList<Item> targetSlotItems = GetSlotItems();
        if (targetSlotItems.Count == 0) { return; }

        Item targetSlotItem = targetSlotItems[0];
        QualityStacked = targetSlotItem.Quality;
        ConditionStacked = targetSlotItem.Condition;
        itemType = targetSlotItem.Prefab;

        if (IsStackFull) { return; }

        ItemInventory? inventory = itemInventory;
        ItemContainer? container = itemContainer;
        ItemPrefab prefab = targetSlotItem.Prefab;
        if (inventory == null || container == null || Entity.Spawner == null) { return; }

        int preserve = SlotPreserveCount(prefab, inventory, container, slotIndex);
        StorePlan plan = ConditionStorageState.PlanStore(currentItemCount, maxItemCount, targetSlotItems.Count, preserve);
        for (int i = 0; i < plan.AbsorbCount; i++)
        {
            Item item = targetSlotItems[preserve];
            if (GameMain.NetworkMember is { IsServer: true })
            {
                ConditionStorageAbsorbedItems.Mark(item);
            }
            Entity.Spawner.AddItemToRemoveQueue(item);
            SetItemCount(currentItemCount + 1);
            MarkInternalRemoval(item);
            inventory.RemoveItem(item);
        }
    }

    /// <summary>
    /// 物品真实离开堆叠槽位后，按缺失的代表物品数量生成一个替代实体。
    /// </summary>
    /// <remarks>
    /// 每次移除最多补偿一个实体，剩余数量继续保存在
    /// <see cref="currentItemCount"/> 中。
    /// </remarks>
    public void OnRemoveItemDone()
    {
        IReadOnlyList<Item> targetSlotItems = GetSlotItems();

        ItemInventory? inventory = itemInventory;
        ItemContainer? container = itemContainer;
        ItemPrefab? prefab = itemType;
        if (prefab == null || inventory == null || container == null || Entity.Spawner == null) { return; }

        int preserve = SlotPreserveCount(prefab, inventory, container, slotIndex);
        TakePlan plan = ConditionStorageState.PlanTake(currentItemCount, targetSlotItems.Count, preserve);
        if (plan.SpawnCount == 0) { return; }

        SetItemCount(plan.NewCount);

        float? condition = float.IsNaN(ConditionStacked) ? null : ConditionStacked;
        Entity.Spawner.AddItemToSpawnQueue(prefab, inventory, condition, QualityStacked, spawnIfInventoryFull: true);
    }
}
