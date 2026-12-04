using Barotrauma;
using System.Collections.Immutable;

namespace ItemIOFramework;

/// <summary>
/// 存储组件自定义网络消息头；显式数值用于保持旧消息兼容。
/// </summary>
internal enum ConditionStorageNetworkHeader
{
    /// <summary>旧版单物品移入请求，仅保留服务端兼容接收。</summary>
    StoreItem = 0,

    /// <summary>当前客户端使用的批量移入请求。</summary>
    StoreBatch = 1,

    /// <summary>当前客户端使用的批量取出请求。</summary>
    TakeBatch = 2
}

[NetworkSerialize]
internal readonly record struct StoreItemRequest(ushort ContainerId, ushort ItemId) : INetSerializableStruct;

/// <summary>批量移入请求，按客户端实际放入顺序传送物品 ID，不传送数量。</summary>
[NetworkSerialize]
internal struct StoreBatchRequest : INetSerializableStruct
{
    internal const int MaxBatchSize = 1024;

    public ulong OperationId;

    public ushort ContainerId;

    // 包含空箱时首先填充的代表物品
    [NetworkSerialize(ArrayMaxSize = MaxBatchSize)]
    public ImmutableArray<ushort> ItemIds;

    public StoreBatchRequest(ulong operationId, ushort containerId, ImmutableArray<ushort> itemIds)
    {
        OperationId = operationId;
        ContainerId = containerId;
        ItemIds = itemIds;
    }
}

/// <summary>
/// 批量取出请求，按客户端实际取出顺序传送物品 ID。
/// </summary>
/// <remarks>
/// 取出必须走自定义协议：服务端不接受客户端对存储库存的库存声明，
/// 否则失步的客户端会把服务端格子里它从未收到过的代表物品声明成"已取走"。
/// </remarks>
[NetworkSerialize]
internal struct TakeBatchRequest : INetSerializableStruct
{
    internal const int MaxBatchSize = 1024;

    public ulong OperationId;

    public ushort ContainerId;

    [NetworkSerialize(ArrayMaxSize = MaxBatchSize)]
    public ImmutableArray<ushort> ItemIds;

    public TakeBatchRequest(ulong operationId, ushort containerId, ImmutableArray<ushort> itemIds)
    {
        OperationId = operationId;
        ContainerId = containerId;
        ItemIds = itemIds;
    }
}
