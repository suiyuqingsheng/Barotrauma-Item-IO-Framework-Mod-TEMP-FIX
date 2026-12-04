using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace ItemIOFramework;

public partial class ConditionStorage
{
    // 本帧等待发送的物品 ID，包含代表物品和被压缩物品
    private readonly List<ushort> pendingStoreItems = new();

    private readonly List<ushort> pendingTakeItems = new();

    private ulong nextStoreOperationId = 1;

    private ulong nextTakeOperationId = 1;

    partial void OnItemPut(Item item)
    {
        if (GameMain.NetworkMember is not { IsClient: true }) { return; }

        pendingStoreItems.Add(item.ID);
        IsActive = true;
    }

    partial void ReportItemTaken(Item item)
    {
        if (GameMain.NetworkMember is not { IsClient: true }) { return; }

        pendingTakeItems.Add(item.ID);
        IsActive = true;
    }

    partial void UpdateProjectSpecific(float deltaTime)
    {
        if (GameMain.NetworkMember is not { IsClient: true }) { return; }

        SendBatches(pendingStoreItems, StoreBatchRequest.MaxBatchSize,
            (operationId, batch) => new StoreBatchRequest(operationId, Item.ID, batch),
            ConditionStorageNetworkHeader.StoreBatch,
            ref nextStoreOperationId);

        SendBatches(pendingTakeItems, TakeBatchRequest.MaxBatchSize,
            (operationId, batch) => new TakeBatchRequest(operationId, Item.ID, batch),
            ConditionStorageNetworkHeader.TakeBatch,
            ref nextTakeOperationId);
    }

    /// <summary>把待发送列表按协议上限拆成多个可靠消息发出去。</summary>
    private void SendBatches<TRequest>(List<ushort> pending, int maxBatchSize,
        Func<ulong, ImmutableArray<ushort>, TRequest> createRequest,
        ConditionStorageNetworkHeader header, ref ulong nextOperationId)
        where TRequest : INetSerializableStruct
    {
        while (pending.Count > 0)
        {
            int batchSize = Math.Min(maxBatchSize, pending.Count);
            ImmutableArray<ushort> batch = pending.Take(batchSize).ToImmutableArray();
            Plugin.GameNetwork.Send(header, createRequest(nextOperationId++, batch));
            pending.RemoveRange(0, batchSize);
        }
    }
}

/// <summary>
/// 客户端存储网络协议的注册入口。
/// </summary>
internal static class ConditionStorageNetworkClient
{
    internal static void Register()
    {
        Plugin.GameNetwork.RegisterNetworkHeaders<ConditionStorageNetworkHeader>();
    }
}
