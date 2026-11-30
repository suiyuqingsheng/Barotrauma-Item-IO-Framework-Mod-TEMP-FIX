using Barotrauma;
using System.Collections.Immutable;

namespace ItemIOFramework;

internal enum ConditionStorageNetworkHeader
{
    StoreItem = 0,
    StoreBatch = 1
}

[NetworkSerialize]
internal readonly record struct StoreItemRequest(ushort ContainerId, ushort ItemId) : INetSerializableStruct;

[NetworkSerialize]
internal struct StoreBatchRequest : INetSerializableStruct
{
    public ulong OperationId;
    public ushort ContainerId;

    [NetworkSerialize(ArrayMaxSize = 1024)]
    public ImmutableArray<ushort> ItemIds;

    public StoreBatchRequest(ulong operationId, ushort containerId, ImmutableArray<ushort> itemIds)
    {
        OperationId = operationId;
        ContainerId = containerId;
        ItemIds = itemIds;
    }
}
