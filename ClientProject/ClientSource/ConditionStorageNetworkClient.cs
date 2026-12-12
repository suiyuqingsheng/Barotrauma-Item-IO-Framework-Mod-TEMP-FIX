using Barotrauma;
using Barotrauma.Plugins;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace ItemIOFramework;

public partial class ConditionStorage
{
    // 本帧等待发送的物品 ID，包含代表物品和被压缩物品
    private readonly List<ushort> pendingStoreItems = new();

    private readonly List<ushort> pendingTakeItems = new();

    private uint nextStoreOperationId = 1;

    private uint nextTakeOperationId = 1;

    partial void OnItemPut(Item item) => QueueItem(pendingStoreItems, item);

    partial void ReportItemTaken(Item item) => QueueItem(pendingTakeItems, item);

    /// <summary>客户端不做本地移动，只把物品排进批量放入请求。</summary>
    partial void QueueStoreRequest(Item item) => QueueItem(pendingStoreItems, item);

    /// <summary>把物品 ID 排进待发送列表，并让组件保持活跃到帧末统一发送。</summary>
    private void QueueItem(List<ushort> pending, Item item)
    {
        if (GameMain.NetworkMember is not { IsClient: true }) { return; }

        pending.Add(item.ID);
        IsActive = true;
    }

    partial void UpdateProjectSpecific(float deltaTime) => SendPendingBatches();

    /// <summary>立即把待发送的批量请求发出去；只排队不放入时组件不会自己更新。</summary>
    partial void FlushRequestsProjSpecific() => SendPendingBatches();

    private void SendPendingBatches()
    {
        if (GameMain.NetworkMember is not { IsClient: true }) { return; }
        if (pendingStoreItems.Count == 0 && pendingTakeItems.Count == 0) { return; }

        SendBatches(pendingStoreItems, ConditionStorageNetworkHeader.StoreBatch, ref nextStoreOperationId);
        SendBatches(pendingTakeItems, ConditionStorageNetworkHeader.TakeBatch, ref nextTakeOperationId);
    }

    /// <summary>把待发送列表按协议上限拆成多个可靠消息发出去。</summary>
    private void SendBatches(List<ushort> pending, ConditionStorageNetworkHeader header, ref uint nextOperationId)
    {
        // 只前进偏移，最后一次性清空；避免每个批次都移动剩余元素形成 O(n²)
        ReadOnlySpan<ushort> pendingItems = CollectionsMarshal.AsSpan(pending);
        for (int offset = 0; offset < pendingItems.Length; offset += BatchRequest.MaxBatchSize)
        {
            int batchSize = Math.Min(BatchRequest.MaxBatchSize, pendingItems.Length - offset);
            Plugin.GameNetwork.Send(header, new BatchRequest(nextOperationId++, Item.ID,
                pendingItems.Slice(offset, batchSize).ToArray()));
        }
        pending.Clear();
    }
}
