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
    private readonly record struct EventData(int ItemCount) : ItemComponent.IEventData;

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
    public void ServerEventWrite(IWriteMessage msg, Client client, [AllowNull] NetEntityEvent.IData extraData = null)
    {
        // 仍然校验事件数据，避免写错格式的事件被当成合法事件发出去
        ExtractEventData<EventData>(extraData);

        // 两端必须使用相同的合法上限；异常存档中的负上限不能在 WriteRangedInteger 中抛出
        int eventMaxCount = Math.Max(0, maxItemCount);
        int eventCount = ConditionStorageState.ClampCount(currentItemCount, eventMaxCount);
        msg.WriteRangedInteger(eventCount, 0, eventMaxCount);
        msg.WriteIdentifier(ItemIdentifier);
        msg.WriteRangedInteger(Math.Clamp(QualityStacked, 0, Quality.MaxQuality), 0, Quality.MaxQuality);
        msg.WriteSingle(ConditionStacked);
    }
}
