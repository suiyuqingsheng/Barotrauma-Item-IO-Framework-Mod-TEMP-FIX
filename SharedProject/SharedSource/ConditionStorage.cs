using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;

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
public partial class ConditionStorage : ItemComponent, IServerSerializable
{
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
    // 驼峰命名是为了兼容存档
    public int currentItemCount
    {
        get => _currentItemCount;
        // 读取存档时由游戏赋值
        set => SetItemCount(value);
    }

    /// <summary>当前堆叠物品的预制体标识，空值表示尚未确定堆叠物品。</summary>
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

    [Editable(MinValueInt = 0, MaxValueInt = Quality.MaxQuality), Serialize(0, IsPropertySaveable.Yes, description: "当前堆叠物品的品质")]
    public int QualityStacked { get; set; }

    /// <summary>生成代表物品时使用的磨损度；NaN 表示由原版按默认值生成。</summary>
    [Editable, Serialize(float.NaN, IsPropertySaveable.Yes, description: "当前堆叠物品的磨损度")]
    public float ConditionStacked { get; set; }

    public ItemPrefab? itemType;

    private int _currentItemCount;

    private ItemContainer? _itemContainer;

    private bool countSyncPending;

    // 上一次创建数量事件时的计数数量，用来跳过内容完全相同的重复事件
    private int lastSyncedCount = int.MinValue;

    public ConditionStorage(Item item, ContentXElement element) : base(item, element) { }

    /// <summary>当前物品自身拥有的库存；角色库存或世界地面不会返回这里。</summary>
    public ItemInventory? itemInventory => Item.OwnInventory;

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

    public bool IsStackFull => currentItemCount >= maxItemCount;

    /// <summary>从库存所有者上查找存储组件；角色库存和地面物品返回 null。</summary>
    /// <remarks>库存写入、移除、交换与丢弃都会走这里，结果按物品缓存。</remarks>
    public static ConditionStorage? GetFromInventory(Inventory inventory)
        => ConditionStorageLookup.GetFromInventory(inventory);

    /// <summary>把当前物品数量发给客户端。只在服务端有效，客户端上不做任何事。</summary>
    /// <remarks>
    /// 数量没有变化时不再重复创建事件。校正路径（拒绝客户端库存声明、拒绝越权请求）
    /// 每次都会走到这里，重复的事件只会堆积在服务端事件队列里拖慢全体客户端的同步。
    /// </remarks>
    public void SyncItemCount(bool force = false)
    {
        if (!force && !countSyncPending && currentItemCount == lastSyncedCount) { return; }

        CreateSyncItemCountEvent();
        lastSyncedCount = currentItemCount;
        countSyncPending = false;
    }

    /// <summary>平台相关的数量事件发送；仅服务端项目提供实现。</summary>
    partial void CreateSyncItemCountEvent();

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

    /// <summary>平台相关的帧末处理；客户端用于刷新批量放入消息。</summary>
    partial void UpdateProjectSpecific(float deltaTime);

    /// <remarks>
    /// 只有服务端是数量的权威方，需要把变化发给客户端；客户端的本地预测值和
    /// 服务端下发的事件值都不需要回发。
    /// </remarks>
    private void SetItemCount(int value)
    {
        if (value == _currentItemCount) { return; }

        if (GameMain.NetworkMember == null || GameMain.NetworkMember.IsServer)
        {
            countSyncPending = true;
        }
        _currentItemCount = value;
        IsActive = true;
    }

    /// <summary>客户端成功放入一个物品后的平台钩子；空箱时的前 7 个代表物品也必须上报。</summary>
    partial void OnItemPut(Item item);

    /// <summary>客户端玩家真实取走一个物品后调用。</summary>
    /// <remarks>
    /// 只有玩家自己发起的取出才应该上报。服务端下发的库存校正同样会走
    /// <see cref="Item.Drop"/>，但那时没有丢弃者，不能算作取出。
    /// </remarks>
    public void OnItemTaken(Item item) => ReportItemTaken(item);

    /// <summary>平台相关的取出上报；仅客户端项目提供实现。</summary>
    partial void ReportItemTaken(Item item);
}
