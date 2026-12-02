using Barotrauma;
using Barotrauma.Plugins;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace ItemIOFramework;

public partial class ConditionStorage
{
    private readonly List<ushort> pendingStoreItems = new();
    private ulong nextStoreOperationId = 1;

    partial void OnItemPut(Item item)
    {
        if (GameMain.NetworkMember is not { IsClient: true }) { return; }

        pendingStoreItems.Add(item.ID);
        IsActive = true;
    }

    partial void UpdateProjectSpecific(float deltaTime)
    {
        if (pendingStoreItems.Count == 0 || GameMain.NetworkMember is not { IsClient: true }) { return; }

        while (pendingStoreItems.Count > 0)
        {
            int batchSize = Math.Min(1024, pendingStoreItems.Count);
            ImmutableArray<ushort> batch = pendingStoreItems.Take(batchSize).ToImmutableArray();
            Plugin.GameNetwork.Send(ConditionStorageNetworkHeader.StoreBatch,
                new StoreBatchRequest(nextStoreOperationId++, Item.ID, batch));
            pendingStoreItems.RemoveRange(0, batchSize);
        }
    }
}

internal static class ConditionStorageNetworkClient
{
    internal static void Register()
    {
        Plugin.GameNetwork.RegisterNetworkHeaders<ConditionStorageNetworkHeader>();
    }
}
