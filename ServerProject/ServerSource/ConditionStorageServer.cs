using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using System.Diagnostics.CodeAnalysis;

namespace ItemIOFramework;

public partial class ConditionStorage
{
    /// <summary>
    /// 发送给客户端的存储状态。
    /// </summary>
    private readonly struct EventData : ItemComponent.IEventData
    {
        /// <summary>
        /// 不占用槽位实体的权威数量。
        /// </summary>
        public readonly int ItemCount;

        /// <summary>
        /// 堆叠物品的原型标识。
        /// </summary>
        public readonly Identifier StackedIdentifier;

        /// <summary>
        /// 堆叠物品的品质。
        /// </summary>
        public readonly int StackedQuality;

        /// <summary>
        /// 堆叠物品的磨损度。
        /// </summary>
        public readonly float StackedCondition;

        /// <summary>
        /// 构造一份发送给客户端的存储状态。
        /// </summary>
        /// <param name="itemCount">不占用槽位实体的权威数量。</param>
        /// <param name="stackedIdentifier">堆叠物品的原型标识。</param>
        /// <param name="stackedQuality">堆叠物品的品质。</param>
        /// <param name="stackedCondition">堆叠物品的磨损度。</param>
        public EventData(int itemCount, Identifier stackedIdentifier, int stackedQuality, float stackedCondition)
        {
            ItemCount = itemCount;
            StackedIdentifier = stackedIdentifier;
            StackedQuality = stackedQuality;
            StackedCondition = stackedCondition;
        }
    }

    /// <summary>
    /// 服务端是唯一知道真实堆叠数量的一方。
    /// </summary>
    /// <returns>当前权威状态的事件数据。</returns>
    public override IEventData ServerGetEventData()
        => new EventData(currentItemCount, ItemIdentifier, QualityStacked, ConditionStacked);

    /// <summary>
    /// 确认事件数据确实是本组件自己的数据，避免写错格式。
    /// </summary>
    /// <param name="data">待校验的物品事件数据。</param>
    /// <returns>事件数据属于本组件时返回 true。</returns>
    public override bool ValidateEventData(NetEntityEvent.IData data)
        => TryExtractEventData<EventData>(data, out _);

    /// <summary>
    /// 创建当前权威状态的状态事件；物品已移除时不再发送。
    /// </summary>
    partial void CreateSyncItemCountEvent()
    {
        if (Item.Removed) { return; }

        Item.CreateServerEvent(this, ServerGetEventData());
    }

    /// <summary>
    /// 把当前权威状态写入服务端组件事件。
    /// </summary>
    /// <remarks>
    /// 这里写的是发送时的当前状态，而不是事件创建时的快照。
    /// 中途加入的客户端只会重放每个数量值的第一条事件（服务端按事件数据去重），
    /// 写快照会让它们停在一个早已过期的数量上。
    /// </remarks>
    /// <param name="msg">待写入的出站消息。</param>
    /// <param name="c">接收事件的客户端。</param>
    /// <param name="extraData">本次事件携带的数据，用于校验格式。</param>
    public void ServerEventWrite(IWriteMessage msg, Client c, [AllowNull] NetEntityEvent.IData extraData = null)
    {
        // 仍然校验事件数据，避免写错格式的事件被当成合法事件发出去
        ExtractEventData<EventData>(extraData);

        // 超出范围的值会让位流错位，进而让客户端整批事件读取失败，所以在这里钳制
        msg.WriteRangedInteger(Math.Clamp(currentItemCount, 0, maxItemCount), 0, maxItemCount);
        msg.WriteIdentifier(ItemIdentifier);
        msg.WriteRangedInteger(Math.Clamp(QualityStacked, 0, Quality.MaxQuality), 0, Quality.MaxQuality);
        msg.WriteSingle(ConditionStacked);
    }
}
