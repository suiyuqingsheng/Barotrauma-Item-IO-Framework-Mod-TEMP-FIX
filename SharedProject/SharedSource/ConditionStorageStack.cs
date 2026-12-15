using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.CompilerServices;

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
    private readonly ItemMarkerSet internalRemovals = new();

    /// <summary>
    /// 计算堆叠槽位必须保留的代表物品数量。
    /// </summary>
    /// <remarks>
    /// 有效堆叠上限由物品原型、容器槽位和原版协议上限共同决定；至少保留一个实体。
    /// 其余物品只计入数量，不占用槽位实体。
    /// </remarks>
    private static int SlotPreserveCount(ItemPrefab prefab, Inventory inventory, ItemContainer container, int slotIndex)
    {
        int stackSize = Math.Min(Math.Min(prefab.GetMaxStackSize(inventory), container.GetMaxStackSize(slotIndex)), Inventory.MaxPossibleStackSize);
        return Math.Max(1, stackSize - 1);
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
        IReadOnlyList<Item> slotItems = GetSlotItems();
        return slotItems.Count > 0 ? slotItems[0] : null;
    }

    public bool SlotContains(Item item)
    {
        IReadOnlyList<Item> slotItems = GetSlotItems();
        for (int i = 0; i < slotItems.Count; i++)
        {
            if (slotItems[i] == item) { return true; }
        }
        return false;
    }

    /// <summary>
    /// 堆叠槽位是否已经不能再接收实体：计数已满，并且槽位里已经保留了完整的代表物品。
    /// </summary>
    /// <remarks>
    /// 计数未满时，槽位里多出来的实体会被压进计数，所以只有在这个状态下再放入的才是真正放不下的那一个。
    /// 读档和复制物品时会先把计数恢复成满的，再逐个放回代表物品，那条路径必须放行，
    /// 否则超出的物品会留在世界里；放行由 <see cref="InventoryPatches.CanBePutInSlotPatch"/> 在读档期间负责。
    /// </remarks>
    public bool IsSlotBlocked
    {
        get
        {
            if (!IsStackFull) { return false; }

            IReadOnlyList<Item> slotItems = GetSlotItems();
            if (slotItems.Count == 0 || itemInventory is not { } inventory || itemContainer is not { } container)
            {
                return false;
            }

            return slotItems.Count >= SlotPreserveCount(slotItems[0].Prefab, inventory, container, slotIndex);
        }
    }

    internal void MarkInternalRemoval(Item item) => internalRemovals.Add(item);

    internal bool TryConsumeInternalRemoval(Item item) => internalRemovals.Consume(item);

    /// <summary>
    /// 取出堆叠槽位、容器与代表物品数量；任何一项缺失都无法安全地改动槽位。
    /// </summary>
    private bool TryResolveStackContext(ItemPrefab prefab, [NotNullWhen(true)] out ItemInventory? inventory, out int preserveCount)
    {
        inventory = itemInventory;
        preserveCount = 0;
        if (inventory == null || itemContainer is not { } container || Entity.Spawner == null) { return false; }

        preserveCount = SlotPreserveCount(prefab, inventory, container, slotIndex);
        return true;
    }

    /// <summary>
    /// 物品成功放入堆叠槽位后更新元数据并压缩超额代表物品。
    /// </summary>
    /// <remarks>
    /// 客户端立即压缩以保持连续放入能力；服务端只压缩自己的权威库存。
    /// 空箱首次放入时，槽位里的代表物品也需要进入批量消息，否则服务端会误判数量。
    /// </remarks>
    public void OnPutItemDone(Item? putItem = null, bool trackForNetwork = false)
    {
        if (trackForNetwork && putItem != null)
        {
            OnItemPut(putItem);
        }

        IReadOnlyList<Item> slotItems = GetSlotItems();
        if (slotItems.Count == 0) { return; }

        Item stackedItem = slotItems[0];
        SetStackMetadata(stackedItem.Prefab, stackedItem.Quality, stackedItem.Condition);

        if (IsStackFull) { return; }

        // 客户端只对本地玩家发起的放入做压缩。服务端下发的放入（库存校正、补偿生成的代表物品）
        // 数量已经由权威事件决定，客户端再吸收一次会让两端数量错开。
        if (!trackForNetwork && GameMain.NetworkMember is { IsClient: true }) { return; }

        if (!TryResolveStackContext(stackedItem.Prefab, out ItemInventory? inventory, out int preserveCount)) { return; }

        int absorbCount = ConditionStorageState.PlanStore(currentItemCount, maxItemCount, slotItems.Count, preserveCount);
        AbsorbItems(slotItems, inventory, preserveCount, absorbCount);
    }

    /// <summary>把槽位里超出保留数量的代表物品逐个转入计数部分。</summary>
    private void AbsorbItems(IReadOnlyList<Item> slotItems, ItemInventory inventory, int preserveCount, int absorbCount)
    {
        for (int i = 0; i < absorbCount; i++)
        {
            Item item = slotItems[preserveCount];
            if (GameMain.NetworkMember is { IsServer: true })
            {
                ConditionStorageAbsorbedItems.Mark(item, this);
            }
            Entity.Spawner.AddItemToRemoveQueue(item);
            MarkInternalRemoval(item);
            inventory.RemoveItem(item);
        }
        SetItemCount(currentItemCount + absorbCount);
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
        if (itemType is not { } prefab) { return; }

        IReadOnlyList<Item> slotItems = GetSlotItems();
        if (slotItems.Count == 0 && currentItemCount == 0)
        {
            // 箱子已经彻底取空：清掉物品类型等元数据，下一次放入可以由新物品重新决定
            ClearStackMetadata();
            return;
        }

        if (!TryResolveStackContext(prefab, out ItemInventory? inventory, out int preserveCount)) { return; }

        int newCount = ConditionStorageState.PlanTake(currentItemCount, slotItems.Count, preserveCount);
        if (newCount == currentItemCount) { return; }

        SetItemCount(newCount);

        float? condition = float.IsNaN(ConditionStacked) ? null : ConditionStacked;
        Entity.Spawner.AddItemToSpawnQueue(prefab, inventory, condition, QualityStacked, spawnIfInventoryFull: true);
    }
}

/// <summary>
/// 记录服务端已经压缩并进入删除队列的物品，防止旧库存事件把它们重新放回库存。
/// </summary>
/// <remarks>
/// 使用弱引用表避免长期持有已销毁物品；只有服务端库存写入路径会读取这些标记。
/// 表里同时记下压缩它的存储组件：批量放入只有在本箱子自己压缩过这个物品时才算已经处理过，
/// 别的箱子压缩的物品必须照常拒绝并校正客户端。
/// </remarks>
internal static class ConditionStorageAbsorbedItems
{
    private static readonly ConditionalWeakTable<Item, ConditionStorage> absorbedItems = [];

    public static void Mark(Item item, ConditionStorage storage) => absorbedItems.AddOrUpdate(item, storage);

    public static bool Contains(Item item) => absorbedItems.TryGetValue(item, out _);

    /// <summary>物品是否是被指定存储组件压缩的。</summary>
    public static bool AbsorbedBy(Item item, ConditionStorage storage) =>
        absorbedItems.TryGetValue(item, out ConditionStorage? absorbingStorage) &&
        ReferenceEquals(absorbingStorage, storage);

    /// <summary>判断当前平台是否允许把物品写入库存；客户端校正状态不受影响。</summary>
    public static bool CanPutOnServer(Item item) =>
        GameMain.NetworkMember is not { IsServer: true } || !Contains(item);

    public static void Clear() => absorbedItems.Clear();
}
