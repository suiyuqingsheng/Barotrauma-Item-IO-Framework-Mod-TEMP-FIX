using Barotrauma;

namespace ItemIOFramework;

/// <summary>
/// 存储组件自定义网络消息头；显式数值用于保持与已部署版本的线协议兼容。
/// </summary>
internal enum ConditionStorageNetworkHeader
{
    /// <summary>当前客户端使用的批量移入请求。</summary>
    StoreBatch = 1,

    /// <summary>当前客户端使用的批量取出请求。</summary>
    TakeBatch = 2
}

/// <summary>
/// 批量请求，按客户端实际放入或取出的顺序传送物品 ID，不传送数量。
/// </summary>
/// <remarks>
/// 取出也必须走自定义协议：服务端不接受客户端对存储库存的库存声明，
/// 否则失步的客户端会把服务端格子里它从未收到过的代表物品声明成"已取走"。
/// <br/><br/>
/// 单条消息按 512 个 ID 切分，512×2 字节加上头部不会超过原版 1170 字节的 MTU，
/// 避免被可靠通道分片。放入与取出共用同一个上限。
/// </remarks>
[NetworkSerialize]
internal struct BatchRequest(uint operationId, ushort containerId, ushort[] itemIds) : INetSerializableStruct
{
    internal const int MaxBatchSize = 512;

    public uint OperationId = operationId;

    public ushort ContainerId = containerId;

    // 放入请求里还包含空箱时首先填充的代表物品。
    // 原版的网络序列化直接支持数组：写出的是"数量 + 逐个 ID"，与旧版使用的不可变数组线格式完全相同，
    // 新旧版本可以互通；同时省掉了发送前的包装和接收后的拷贝。
    [NetworkSerialize(ArrayMaxSize = MaxBatchSize)]
    public ushort[] ItemIds = itemIds;
}
