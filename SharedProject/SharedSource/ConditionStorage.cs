using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace ItemIOFramework;

/// <summary>
/// 把物品堆叠保存在物品自身的 <see cref="ItemContainer"/> 里，并记录堆叠中的物品数量。
/// 数量以服务端为准并同步给客户端，保证两端显示的数量一致。
/// </summary>
/// <remarks>
/// 该组件通过 <see cref="Barotrauma.Plugins.IItemComponentRegistrar"/> 注册到游戏，
/// 正因如此内容包里才能使用 <c>&lt;ConditionStorage /&gt;</c> 元素。
/// <br/><br/>
/// 数量不变量：实际总量 = <see cref="currentItemCount"/> + 堆叠槽位中的实体数量。
/// <see cref="currentItemCount"/> 只保存不占用实体槽位的部分，槽位始终保留若干代表物品。
/// 槽位读写与压缩补偿在 <see cref="ConditionStorage"/> 的另一部分里实现。
/// </remarks>
public partial class ConditionStorage(Item item, ContentXElement element) : ItemComponent(item, element), IServerSerializable
{
    /// <summary>
    /// 只能被消费一次的物品标记集合。
    /// </summary>
    /// <remarks>
    /// 本地取出标记和内部压缩标记都遵循同一套规则：标记必须在所有分支上被消费，
    /// 否则会滞留下来让之后的移除被误判；匹配不上时顺手清掉已经销毁的物品，
    /// 避免集合长期持有它们、让已删除的物品无法被回收。
    /// </remarks>
    private sealed class ItemMarkerSet
    {
        private readonly HashSet<Item> items = [];

        public void Add(Item item) => items.Add(item);

        public bool Consume(Item item)
        {
            if (items.Remove(item)) { return true; }

            items.RemoveWhere(static markedItem => markedItem.Removed);
            return false;
        }
    }

    [Serialize(0, IsPropertySaveable.No, description: "同一物品的 ItemContainer 组件中用于堆叠的槽位索引")]
    public int slotIndex { get; private set; }

    [Serialize(true, IsPropertySaveable.No, description: "显示堆叠物品的数量和百分比")]
    public bool showCount { get; private set; }

    [Serialize(1024, IsPropertySaveable.No, description: "最多可以堆叠的物品数量")]
    public int maxItemCount { get; private set; }

    [Serialize(true, IsPropertySaveable.No, description: "显示堆叠物品的图标")]
    public bool showIcon { get; private set; }

    [Serialize(0.6f, IsPropertySaveable.No, description: "图标相对于满格的缩放比例")]
    public float iconScale { get; private set; }

    [Serialize(0.0f, IsPropertySaveable.No, description: "图标的水平偏移")]
    public float iconShiftX { get; private set; }

    [Serialize(0.1f, IsPropertySaveable.No, description: "图标的垂直偏移，向下为正")]
    public float iconShiftY { get; private set; }

    /// <summary>不占用槽位实体的堆叠数量；实际总量还需加上槽位中保留的代表物品。</summary>
    [Editable(MinValueInt = 0, MaxValueInt = int.MaxValue), Serialize(0, IsPropertySaveable.Yes, description: "当前的物品数量")]
    // 属性名沿用旧版的小驼峰写法，改名会让旧存档读不出数量
    public int currentItemCount
    {
        get => itemCount;
        // 读取存档时由游戏赋值
        set => SetItemCount(value);
    }

    /// <summary>当前堆叠物品的预制体标识，空值表示尚未确定堆叠物品。</summary>
    [Editable, Serialize("", IsPropertySaveable.Yes, description: "当前堆叠的物品")]
    public Identifier ItemIdentifier
    {
        get => itemType?.Identifier ?? Identifier.Empty;
        set => itemType = value.IsEmpty ? null : ItemPrefab.Find("", value);
    }

    [Editable(MinValueInt = 0, MaxValueInt = Quality.MaxQuality), Serialize(0, IsPropertySaveable.Yes, description: "当前堆叠物品的品质")]
    public int QualityStacked { get; set; }

    /// <summary>生成代表物品时使用的磨损度；NaN 表示由原版按默认值生成。</summary>
    [Editable, Serialize(float.NaN, IsPropertySaveable.Yes, description: "当前堆叠物品的磨损度")]
    public float ConditionStacked { get; set; }

    public ItemPrefab? itemType;

    private int itemCount;

    private ItemContainer? cachedItemContainer;

    // 原版组件列表创建后不再变化；缺失结果也必须缓存，否则每帧都会重复字典查找
    private bool itemContainerLookupDone;

    // 上一次创建数量事件时的计数数量，用来跳过内容完全相同的重复事件
    private int lastSyncedCount = int.MinValue;

    // 本帧更新完成后待停用的组件；停用放到帧末钩子里，避免在 Item.Update 遍历组件时移除自己
    private static readonly HashSet<ConditionStorage> pendingDeactivations = new();

    private static readonly List<ConditionStorage> pendingDeactivationBuffer = new();

    private bool deactivationPending;

    // 本机玩家发起的取出；只有这些移除才允许客户端做本地数量预测
    private readonly ItemMarkerSet pendingLocalTakes = new();

    // 表示"该物品没有存储组件"的哨兵值
    private static readonly object noStorage = new();

    private static readonly ConditionalWeakTable<Item, object> storageByItem = [];

    /// <summary>当前物品自身拥有的库存；角色库存或世界地面不会返回这里。</summary>
    public ItemInventory? itemInventory => Item.OwnInventory;

    /// <remarks>
    /// 物品的组件列表在创建之后就不会再变化，所以这里只查找一次并缓存下来。
    /// <see cref="Item.GetComponent{T}"/> 每次调用都要做一次按类型的字典查找，
    /// 而这个属性在客户端绘制槽位时每帧都会被访问。
    /// </remarks>
    public ItemContainer? itemContainer
    {
        get
        {
            if (!itemContainerLookupDone)
            {
                cachedItemContainer = Item.GetComponent<ItemContainer>();
                itemContainerLookupDone = true;
            }
            return cachedItemContainer;
        }
    }

    public bool IsStackFull => currentItemCount >= maxItemCount;

    /// <summary>从库存所有者上查找存储组件；角色库存和地面物品返回 null。</summary>
    /// <remarks>
    /// 物品的组件列表在创建之后就不会再变化，所以查找结果可以一直缓存到物品销毁。
    /// 弱引用表保证缓存不会延长物品的生命周期；"没有存储组件"也用哨兵对象记下来，
    /// 这样没有该组件的物品同样只需要查一次。库存写入、移除、交换与丢弃都会走到这里，
    /// 缓存命中时只剩一次弱表查询。
    /// </remarks>
    public static ConditionStorage? GetFromInventory(Inventory inventory)
    {
        if (inventory.Owner is not Item parentItem) { return null; }

        if (storageByItem.TryGetValue(parentItem, out object? cached))
        {
            return cached as ConditionStorage;
        }

        ConditionStorage? storage = parentItem.GetComponent<ConditionStorage>();
        storageByItem.AddOrUpdate(parentItem, storage is null ? noStorage : storage);
        return storage;
    }

    /// <summary>清空组件查找缓存；插件卸载时调用，避免静态表继续持有游戏对象。</summary>
    public static void ClearLookup()
    {
        storageByItem.Clear();
        pendingDeactivations.Clear();
        pendingDeactivationBuffer.Clear();
    }

    /// <summary>延后到帧末再停用组件，避免在 Item.Update 遍历组件列表时移除自己跳过后续组件。</summary>
    private void ScheduleDeactivation()
    {
        if (deactivationPending) { return; }
        deactivationPending = true;
        pendingDeactivations.Add(this);
    }

    /// <summary>组件重新有工作要做；如果之前已排队停用，则取消本次停用。</summary>
    private void Activate()
    {
        if (deactivationPending)
        {
            deactivationPending = false;
            pendingDeactivations.Remove(this);
        }
        IsActive = true;
    }

    /// <summary>在游戏逻辑更新结束后统一停用本帧完成工作的存储组件。</summary>
    public static void FlushPendingDeactivations(float deltaTime)
    {
        if (pendingDeactivations.Count == 0) { return; }

        pendingDeactivationBuffer.AddRange(pendingDeactivations);
        pendingDeactivations.Clear();
        foreach (ConditionStorage storage in pendingDeactivationBuffer)
        {
            if (!storage.deactivationPending) { continue; }
            storage.deactivationPending = false;
            storage.IsActive = false;
        }
        pendingDeactivationBuffer.Clear();
    }

    /// <summary>把当前物品数量发给客户端。只在服务端有效，客户端上不做任何事。</summary>
    /// <remarks>
    /// 数量没有变化时不再重复创建事件。校正路径（拒绝客户端库存声明、拒绝越权请求）
    /// 每次都会走到这里，重复的事件只会堆积在服务端事件队列里拖慢全体客户端的同步。
    /// </remarks>
    public void SyncItemCount(bool force = false)
    {
        if (!force && currentItemCount == lastSyncedCount) { return; }

        CreateSyncItemCountEvent();
        lastSyncedCount = currentItemCount;
    }

    /// <summary>平台相关的数量事件发送；仅服务端项目提供实现。</summary>
    partial void CreateSyncItemCountEvent();

    public override void Update(float deltaTime, Camera cam)
    {
        base.Update(deltaTime, cam);
        SyncItemCount();
        UpdateProjectSpecific(deltaTime);
        ScheduleDeactivation();
    }

    /// <summary>平台相关的帧末处理；客户端用于刷新批量放入消息。</summary>
    partial void UpdateProjectSpecific(float deltaTime);

    /// <remarks>
    /// 只有服务端是数量的权威方，需要把变化发给客户端；客户端的本地预测值和
    /// 服务端下发的事件值都不需要回发。
    /// </remarks>
    private void SetItemCount(int value)
    {
        if (value == itemCount) { return; }

        itemCount = value;
        Activate();
    }

    /// <summary>客户端成功放入一个物品后的平台钩子；空箱时的前 7 个代表物品也必须上报。</summary>
    partial void OnItemPut(Item item);

    /// <summary>客户端玩家真实取走或箱间转移一个物品后调用。</summary>
    /// <remarks>
    /// 只有玩家自己发起的取出才应该上报。服务端下发的库存校正同样会走
    /// <see cref="Item.Drop"/>，但那时没有丢弃者，不能算作取出。
    /// 放入另一个存储箱时只登记本地预测，不上报取出请求：搬运由目标箱的批量请求完成，
    /// 否则目标箱拒绝时来源箱会被服务端丢到地上。
    /// </remarks>
    public void OnItemTaken(Item item, bool reportToServer = true)
    {
        pendingLocalTakes.Add(item);
        if (reportToServer) { ReportItemTaken(item); }
    }

    /// <summary>
    /// 这次移除是否要执行取出补偿。
    /// </summary>
    /// <remarks>
    /// 服务端和单机是数量的权威方，任何移除都要处理。客户端只处理本机玩家发起的取出：
    /// 服务端下发的库存变更（例如机器消耗、库存校正）已经由权威数量事件决定数量，
    /// 客户端再本地减一次就会和权威值错开，而且客户端无法补回代表物品
    /// （生成队列在客户端是空操作），错开之后只能等下一次数量变化才被纠正。
    /// </remarks>
    public bool ShouldHandleRemoval(Item item)
    {
        if (GameMain.NetworkMember is not { IsClient: true }) { return true; }

        return pendingLocalTakes.Consume(item);
    }

    /// <summary>平台相关的取出上报；仅客户端项目提供实现。</summary>
    partial void ReportItemTaken(Item item);

    /// <summary>
    /// 把物品排进本箱子的批量放入请求，由服务端完成移动；仅客户端项目提供实现。
    /// </summary>
    /// <remarks>
    /// 联网客户端不能用本地放入来转移物品：本地移动不会通知来源库存，
    /// 服务端对来源库存的陈旧状态会把物品加回去，客户端数量却不会跟着回退。
    /// </remarks>
    public void RequestStore(Item item) => QueueStoreRequest(item);

    partial void QueueStoreRequest(Item item);

    /// <summary>
    /// 立即把待发送的批量请求发出去，不依赖组件的帧更新；仅客户端项目提供实现。
    /// </summary>
    /// <remarks>
    /// 只排队不放入时没有东西会激活箱子组件，队列会一直堆到下一次帧更新才发出。
    /// </remarks>
    public void FlushRequests() => FlushRequestsProjSpecific();

    partial void FlushRequestsProjSpecific();
}
