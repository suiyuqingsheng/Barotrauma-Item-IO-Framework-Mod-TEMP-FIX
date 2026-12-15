using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using System.Diagnostics.CodeAnalysis;

namespace ItemIOFramework;

public partial class ConditionStorage
{
    /// <summary>
    /// 服务端数量事件的数据；不携带任何字段，作为同一存储组件的固定去重键。
    /// </summary>
    /// <remarks>
    /// 服务端的事件去重和局内 <c>uniqueEvents</c> 都按事件数据比较：
    /// 数据固定不变时，未发送的重复事件会合并，局内每个组件只保留一条唯一样本，
    /// 不会随着数量值增加而在 <c>uniqueEvents</c> 里永久堆积。
    /// 写出事件时读取的是当前值，所以中途加入的客户端重放这条样本事件就能拿到最新状态，
    /// 不需要在客户端加入回合时额外创建事件广播给所有玩家。
    /// </remarks>
    private readonly record struct EventData : ItemComponent.IEventData;

    public override IEventData ServerGetEventData() => new EventData();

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
    /// 服务端会合并同一组件的重复事件，中途加入的客户端只重放每个组件唯一的样本事件，
    /// 写快照会让它们停在一个早已过期的状态上。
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
