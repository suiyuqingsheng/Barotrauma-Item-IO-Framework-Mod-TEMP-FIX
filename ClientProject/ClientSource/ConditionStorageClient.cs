using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;

namespace ItemIOFramework;

public partial class ConditionStorage
{
    /// <summary>
    /// 最后一次收到的服务端消息的时间戳，用来丢弃过期的事件。
    /// </summary>
    private float lastUpdateTime;

    /// <summary>
    /// 读取服务端发来的权威状态。
    /// </summary>
    /// <remarks>
    /// 网络事件可能乱序到达，因此只接受时间戳不早于最后一次已应用状态的消息。
    /// <br/><br/>
    /// 堆叠物品的原型、品质和磨损度同样由服务端下发：中途加入的客户端不会经历任何一次
    /// 放入或取出，只靠本地推断拿不到这些值，而它们决定取出补偿与后续放入校验。
    /// </remarks>
    /// <param name="msg">待读取的入站消息。</param>
    /// <param name="sendingTime">服务端发送这条消息的时间戳。</param>
    public void ClientEventRead(IReadMessage msg, float sendingTime)
    {
        int count = msg.ReadRangedInteger(0, maxItemCount);
        Identifier stackedIdentifier = msg.ReadIdentifier();
        int stackedQuality = msg.ReadRangedInteger(0, Quality.MaxQuality);
        float stackedCondition = msg.ReadSingle();

        if (lastUpdateTime > sendingTime)
        {
            // 过期的消息，状态要丢弃，但仍然必须从流里读出来
            return;
        }

        lastUpdateTime = sendingTime;

        ItemIdentifier = stackedIdentifier;
        QualityStacked = stackedQuality;
        ConditionStacked = stackedCondition;
        SetItemCount(count);
    }
}
