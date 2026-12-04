using Barotrauma;
using Barotrauma.Networking;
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
    /// 本帧等待发送的已取出物品 ID。
    /// </summary>
    private readonly List<ushort> pendingTakeItems = new();

    /// <summary>
    /// 下一个批量移入操作编号；同一客户端对同一箱子单调递增。
    /// </summary>
    private ulong nextStoreOperationId = 1;

    /// <summary>
    /// 下一个批量取出操作编号；同一客户端对同一箱子单调递增。
    /// </summary>
    private ulong nextTakeOperationId = 1;

    /// <summary>
    /// 记录一次由玩家操作产生的放入，并激活组件以便在帧末发送。
    /// </summary>
    /// <param name="item">本次成功放入的物品。</param>
    partial void OnItemPut(Item item)
    {
        if (GameMain.NetworkMember is not { IsClient: true }) { return; }

        pendingStoreItems.Add(item.ID);
        IsActive = true;
    }

    /// <summary>
    /// 记录一次由玩家操作产生的取出，并激活组件以便在帧末发送。
    /// </summary>
    /// <param name="item">本次被玩家取走的物品。</param>
    partial void ReportItemTaken(Item item)
    {
        if (GameMain.NetworkMember is not { IsClient: true }) { return; }

        pendingTakeItems.Add(item.ID);
        IsActive = true;
    }

    /// <summary>
    /// 帧末将待发送物品按协议上限拆分并可靠发送。
    /// </summary>
    /// <param name="deltaTime">距上一帧的秒数。</param>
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

    /// <summary>
    /// 把待发送列表按协议上限拆成多个可靠消息发出去。
    /// </summary>
    /// <typeparam name="TRequest">本次发送使用的请求结构。</typeparam>
    /// <param name="pending">待发送的物品 ID，发送后会被清空。</param>
    /// <param name="maxBatchSize">单个消息允许携带的最大物品数量。</param>
    /// <param name="createRequest">按操作编号与物品 ID 构造请求。</param>
    /// <param name="header">本次发送使用的消息头。</param>
    /// <param name="nextOperationId">下一个操作编号，每发一条递增一次。</param>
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
    /// <summary>
    /// 注册自定义网络消息头；客户端只发送消息，不注册服务端处理器。
    /// </summary>
    internal static void Register()
    {
        Plugin.GameNetwork.RegisterNetworkHeaders<ConditionStorageNetworkHeader>();
    }
}
