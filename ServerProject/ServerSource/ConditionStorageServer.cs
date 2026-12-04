using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using System.Diagnostics.CodeAnalysis;

namespace ItemIOFramework;

public partial class ConditionStorage
{
    /// <summary>
    /// 数量状态事件的数据；只带数量，用来让服务端按数量值去重。
    /// </summary>
    /// <remarks>
    /// 写出事件时写的是当前值而不是这里的快照，所以原型、品质和磨损度不需要放进快照。
    /// </remarks>
    private readonly struct EventData : ItemComponent.IEventData
    {
        public readonly int ItemCount;

        public EventData(int itemCount)
        {
            ItemCount = itemCount;
        }
    }

    public override IEventData ServerGetEventData() => new EventData(currentItemCount);

    public override bool ValidateEventData(NetEntityEvent.IData data)
        => TryExtractEventData<EventData>(data, out _);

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
