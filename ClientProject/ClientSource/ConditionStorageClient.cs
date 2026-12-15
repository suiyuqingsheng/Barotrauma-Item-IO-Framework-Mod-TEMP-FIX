using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;

namespace ItemIOFramework;

public partial class ConditionStorage
{
    private float lastUpdateTime;

    /// <remarks>
    /// 网络事件可能乱序到达，因此只接受时间戳不早于最后一次已应用状态的消息。
    /// <br/><br/>
    /// 堆叠物品的原型、品质和磨损度同样由服务端下发：中途加入的客户端不会经历任何一次
    /// 放入或取出，只靠本地推断拿不到这些值，而它们决定取出补偿与后续放入校验；
    /// 空箱的元数据也会通过事件清空，客户端随之解除对旧物品类型的锁定。
    /// </remarks>
    public void ClientEventRead(IReadMessage msg, float sendingTime)
    {
        int count = msg.ReadRangedInteger(0, Math.Max(0, maxItemCount));
        Identifier stackedIdentifier = msg.ReadIdentifier();
        int stackedQuality = msg.ReadRangedInteger(0, Quality.MaxQuality);
        float stackedCondition = msg.ReadSingle();

        if (lastUpdateTime > sendingTime)
        {
            // 过期的消息，状态要丢弃，但仍然必须从流里读出来
            return;
        }

        lastUpdateTime = sendingTime;

        ItemPrefab? stackedPrefab = stackedIdentifier.IsEmpty ? null : ItemPrefab.Find("", stackedIdentifier);
        SetStackMetadata(stackedPrefab, stackedQuality, stackedCondition);
        SetItemCount(count);
    }
}
