using Barotrauma;
using Barotrauma.Plugins;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace ItemIOFramework;

public partial class ConditionStorage
{
    /// <summary>
    /// 本帧等待发送的物品 ID，包含代表物品和被压缩物品。
    /// </summary>
    private readonly List<ushort> pendingStoreItems = new();

    /// <summary>
    /// 下一个批量移入操作编号；同一客户端对同一箱子单调递增。
    /// </summary>
    private ulong nextStoreOperationId = 1;

    /// <summary>
    /// 记录一次由玩家操作产生的放入，并激活组件以便在帧末发送。
    /// </summary>
    partial void OnItemPut(Item item)
    {
        if (GameMain.NetworkMember is not { IsClient: true }) { return; }

        pendingStoreItems.Add(item.ID);
        IsActive = true;
    }

    /// <summary>
    /// 帧末将待发送物品按协议上限拆分并可靠发送。
    /// </summary>
    partial void UpdateProjectSpecific(float deltaTime)
    {
        if (pendingStoreItems.Count == 0 || GameMain.NetworkMember is not { IsClient: true }) { return; }

        while (pendingStoreItems.Count > 0)
        {
            int batchSize = Math.Min(StoreBatchRequest.MaxBatchSize, pendingStoreItems.Count);
            ImmutableArray<ushort> batch = pendingStoreItems.Take(batchSize).ToImmutableArray();
            Plugin.GameNetwork.Send(ConditionStorageNetworkHeader.StoreBatch,
                new StoreBatchRequest(nextStoreOperationId++, Item.ID, batch));
            pendingStoreItems.RemoveRange(0, batchSize);
        }
    }
}

/// <summary>
/// 客户端存储网络协议的注册入口。
/// </summary>
internal static class ConditionStorageNetworkClient
{
    /// <summary>
    /// 注册自定义网络消息头；客户端只发送消息，不注册服务端处理器。
    /// </summary>
    internal static void Register()
    {
        Plugin.GameNetwork.RegisterNetworkHeaders<ConditionStorageNetworkHeader>();
    }
}
