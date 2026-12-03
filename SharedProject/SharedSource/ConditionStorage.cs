using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ItemIOFramework;

/// <summary>
/// 把物品堆叠保存在物品自身的 <see cref="ItemContainer"/> 里，并记录堆叠中的物品数量。
/// 数量以服务端为准并同步给客户端，保证两端显示的数量一致。
/// </summary>
/// <remarks>
/// 该组件通过 <see cref="Barotrauma.Plugins.IItemComponentRegistrar"/> 注册到游戏，
/// 正因如此内容包里才能使用 <c>&lt;ConditionStorage /&gt;</c> 元素。
/// <br/><br/>
/// 数量通过游戏自带的物品组件状态事件同步，客户端与服务端各自实现
/// <see cref="IServerSerializable"/> 的对应方法。
/// <br/><br/>
/// 数量不变量：实际总量 = <see cref="currentItemCount"/> + 堆叠槽位中的实体数量。
/// <see cref="currentItemCount"/> 只保存不占用实体槽位的部分，槽位始终保留若干代表物品。
/// </remarks>
public partial class ConditionStorage : ItemComponent, IServerSerializable
{
    /// <summary>
    /// 同一物品的 <see cref="ItemContainer"/> 中用于堆叠的槽位索引。
    /// </summary>
    [Serialize(0, IsPropertySaveable.No, description: "同一物品的 ItemContainer 组件中用于堆叠的槽位索引")]
    public int slotIndex { get; private set; }

    /// <summary>
    /// 是否在背包槽位上绘制堆叠数量和百分比。
    /// </summary>
    [Serialize(true, IsPropertySaveable.No, description: "显示堆叠物品的数量和百分比")]
    public bool showCount { get; private set; }

    /// <summary>
    /// 堆叠数量上限，不包含槽位中保留的代表物品。
    /// </summary>
    [Serialize(1024, IsPropertySaveable.No, description: "最多可以堆叠的物品数量")]
    public int maxItemCount { get; private set; }

    /// <summary>
    /// 是否绘制当前堆叠物品的图标。
    /// </summary>
    [Serialize(true, IsPropertySaveable.No, description: "显示堆叠物品的图标")]
    public bool showIcon { get; private set; }

    /// <summary>
    /// 堆叠图标相对于原始物品图标的缩放比例。
    /// </summary>
    [Serialize(0.6f, IsPropertySaveable.No, description: "图标相对于满格的缩放比例")]
    public float iconScale { get; private set; }

    /// <summary>
    /// 堆叠图标相对于槽位中心的水平偏移，单位为槽位宽度比例。
    /// </summary>
    [Serialize(0.0f, IsPropertySaveable.No, description: "图标的水平偏移")]
    public float iconShiftX { get; private set; }

    /// <summary>
    /// 堆叠图标相对于槽位中心的垂直偏移，单位为槽位高度比例，正值向下。
    /// </summary>
    [Serialize(0.1f, IsPropertySaveable.No, description: "图标的垂直偏移，向下为正")]
    public float iconShiftY { get; private set; }

    /// <summary>
    /// 不占用槽位实体的堆叠数量；实际总量还需加上槽位中保留的代表物品。
    /// </summary>
    [Editable(MinValueInt = 0, MaxValueInt = int.MaxValue), Serialize(0, IsPropertySaveable.Yes, description: "当前的物品数量")]
    // 驼峰命名是为了兼容存档
    public int currentItemCount
    {
        get => _currentItemCount;
        // 读取存档时由游戏赋值
        set => SetItemCount(value, false);
    }

    /// <summary>
    /// 当前堆叠物品的预制体标识，空值表示尚未确定堆叠物品。
    /// </summary>
    [Editable, Serialize("", IsPropertySaveable.Yes, description: "当前堆叠的物品")]
    public Identifier ItemIdentifier
    {
        get => itemType?.Identifier ?? Identifier.Empty;
        set
        {
            if (value.IsEmpty)
            {
                itemType = null;
            }
            else
            {
                itemType = ItemPrefab.Find("", value);
            }
        }
    }

    /// <summary>
    /// 生成代表物品时使用的品质。
    /// </summary>
    [Editable(MinValueInt = 0, MaxValueInt = Quality.MaxQuality), Serialize(0, IsPropertySaveable.Yes, description: "当前堆叠物品的品质")]
    public int QualityStacked { get; set; }

    /// <summary>
    /// 生成代表物品时使用的磨损度；NaN 表示由原版按默认值生成。
    /// </summary>
    [Editable, Serialize(float.NaN, IsPropertySaveable.Yes, description: "当前堆叠物品的磨损度")]
    public float ConditionStacked { get; set; }

    /// <summary>
    /// 当前被堆叠物品的原型。
    /// </summary>
    public ItemPrefab? itemType;

    /// <summary>
    /// <see cref="currentItemCount"/> 的实际存储值。
    /// </summary>
    private int _currentItemCount;

    /// <summary>
    /// 缓存下来的 ItemContainer 组件。
    /// </summary>
    private ItemContainer? _itemContainer;

    /// <summary>
    /// 堆叠槽位索引无效并已报告过时置位，避免同一条错误被反复记录。
    /// </summary>
    private bool invalidSlotIndexReported;

    /// <summary>
    /// 压缩流程即将移除的物品。移除补丁消费这些标记，避免把内部压缩误判为玩家取出。
    /// </summary>
    private readonly HashSet<Item> internalRemovals = [];

    /// <summary>
    /// 服务端数量已变化但尚未发送状态事件。
    /// </summary>
    private bool countSyncPending;

    /// <summary>
    /// 由内容包创建存储组件。
    /// </summary>
    public ConditionStorage(Item item, ContentXElement element) : base(item, element) { }

    /// <summary>
    /// 当前物品自身拥有的库存；角色库存或世界地面不会返回这里。
    /// </summary>
    public ItemInventory? itemInventory => Item.OwnInventory;

    /// <summary>
    /// 物品自身的 ItemContainer 组件。
    /// </summary>
    /// <remarks>
    /// 物品的组件列表在创建之后就不会再变化，所以这里只查找一次并缓存下来。
    /// <see cref="Item.GetComponent{T}"/> 内部用的是 LINQ，会产生一次额外的内存分配，
    /// 而这个属性在客户端绘制槽位时每帧都会被访问。
    /// </remarks>
    public ItemContainer? itemContainer
    {
        get
        {
            _itemContainer ??= Item.GetComponent<ItemContainer>();
            return _itemContainer;
        }
    }

    /// <summary>
    /// 不占实体的数量是否已达到上限。
    /// </summary>
    public bool IsStackFull => currentItemCount >= maxItemCount;

    /// <summary>
    /// 不占实体的计数部分是否为空。
    /// </summary>
    public bool IsStackEmpty => currentItemCount <= 0;

    /// <summary>
    /// 把当前物品数量发给客户端。只在服务端有效，客户端上不做任何事。
    /// </summary>
    public void SyncItemCount()
    {
        CreateSyncItemCountEvent();
        countSyncPending = false;
    }

    /// <summary>
    /// 平台相关的数量事件发送；仅服务端项目提供实现。
    /// </summary>
    partial void CreateSyncItemCountEvent();

    /// <summary>
    /// 发送待同步数量并执行平台相关的帧末处理。
    /// </summary>
    public override void Update(float deltaTime, Camera cam)
    {
        base.Update(deltaTime, cam);
        if (countSyncPending)
        {
            SyncItemCount();
        }
        UpdateProjectSpecific(deltaTime);
        IsActive = false;
    }

    /// <summary>
    /// 平台相关的帧末处理；客户端用于刷新批量放入消息。
    /// </summary>
    partial void UpdateProjectSpecific(float deltaTime);

    /// <summary>
    /// 更新数量并区分服务端权威值与客户端预测值。
    /// </summary>
    /// <param name="value">新的计数数量，不包含槽位代表物品。</param>
    /// <param name="is_network_event">是否来自服务端数量事件。</param>
    private void SetItemCount(int value, bool is_network_event = false)
    {
        if (value == _currentItemCount) { return; }

        if (is_network_event || GameMain.NetworkMember == null || GameMain.NetworkMember.IsServer)
        // 权威数量。如果是服务端，之后还需要把它发给客户端。
        {
            if (GameMain.NetworkMember == null || GameMain.NetworkMember.IsServer)
            {
                countSyncPending = true;
            }
            OnCountActualChanged();
        }
        // 预测数量，之后会被服务端的值重置。
        else
        {
            OnCountPredictionChanged();
        }
        _currentItemCount = value;
        IsActive = true;
    }

    /// <summary>
    /// 权威数量发生变化后的平台钩子。
    /// </summary>
    partial void OnCountActualChanged();

    /// <summary>
    /// 客户端预测数量发生变化后的平台钩子。
    /// </summary>
    partial void OnCountPredictionChanged();

    /// <summary>
    /// 客户端成功放入一个物品后的平台钩子；空箱时的前 7 个代表物品也必须上报。
    /// </summary>
    partial void OnItemPut(Item item);

    /// <summary>
    /// 容器槽位中保持可见的物品数量。其余的物品只计数，不实际显示。
    /// </summary>
    /// <summary>
    /// 计算堆叠槽位必须保留的代表物品数量。
    /// </summary>
    /// <remarks>
    /// 有效堆叠上限由物品原型、容器槽位和原版协议上限共同决定；至少保留一个实体。
    /// </remarks>
    public static int SlotPreserveCount(ItemPrefab prefab, Inventory inventory, ItemContainer container, int slot_index)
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

    /// <summary>
    /// 从库存所有者上查找存储组件；角色库存和地面物品返回 null。
    /// </summary>
    public static ConditionStorage? GetFromInventory(Inventory inventory)
    {
        if (inventory.Owner is Item parentItem)
        {
            return parentItem.GetComponent<ConditionStorage>();
        }
        else
        {
            return null;
        }
    }

    /// <summary>
    /// 当前存放在堆叠槽位里的物品。
    /// </summary>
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

    /// <summary>
    /// 当前被堆叠的物品，槽位为空时返回 null。
    /// </summary>
    public Item? GetStackedItem()
    {
        foreach (Item item in GetSlotItems())
        {
            return item;
        }
        return null;
    }

    /// <summary>
    /// 判断物品是否位于当前堆叠槽位。
    /// </summary>
    public bool SlotContains(Item item)
    {
        foreach (Item slotItem in GetSlotItems())
        {
            if (slotItem == item) { return true; }
        }
        return false;
    }

    /// <summary>
    /// 标记一次由压缩流程发起的内部移除。
    /// </summary>
    public void MarkInternalRemoval(Item item) => internalRemovals.Add(item);

    /// <summary>
    /// 消费内部移除标记；每个标记只应匹配一次真实移除。
    /// </summary>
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
    /// <param name="user">执行放入操作的角色，可为 null。</param>
    /// <param name="putItem">本次成功放入的物品；用于客户端网络上报。</param>
    /// <param name="trackForNetwork">是否允许上报本次放入，服务端校正路径应传 false。</param>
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
    /// 每次移除最多补偿一个实体，剩余数量继续保存在 <see cref="currentItemCount"/> 中。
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
