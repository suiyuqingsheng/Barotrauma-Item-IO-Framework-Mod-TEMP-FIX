using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;

namespace ItemIOFramework;

internal static class ConditionStorageNetworkServer
{
    internal static void Register()
    {
        Plugin.GameNetwork.RegisterNetworkHeaders<ConditionStorageNetworkHeader>();
        Plugin.GameNetwork.RegisterHandler<ConditionStorageNetworkHeader, StoreItemRequest>(
            ConditionStorageNetworkHeader.StoreItem, HandleStoreItem);
        Plugin.GameNetwork.RegisterHandler<ConditionStorageNetworkHeader, StoreBatchRequest>(
            ConditionStorageNetworkHeader.StoreBatch, HandleStoreBatch);
    }

    internal static void HandleStoreItem(StoreItemRequest request, Client client)
    {
        if (client.Character is not { } character) { return; }
        if (Entity.FindEntityByID(request.ContainerId) is not Item { Removed: false } containerItem ||
            containerItem.GetComponent<ConditionStorage>() is not { } storage)
        {
            return;
        }

        storage.ServerStoreItem(client, request.ItemId);
    }

    internal static void HandleStoreBatch(StoreBatchRequest request, Client client)
    {
        if (client.Character is not { } character) { return; }
        if (Entity.FindEntityByID(request.ContainerId) is not Item { Removed: false } containerItem ||
            containerItem.GetComponent<ConditionStorage>() is not { } storage)
        {
            return;
        }

        storage.ServerStoreBatch(client, request);
    }
}

public partial class ConditionStorage
{
    private readonly ConditionalWeakTable<Client, StoreOperationState> lastStoreOperationIds = new();

    private sealed class StoreOperationState
    {
        public ulong LastOperationId;
    }

    internal void ServerStoreItem(Client client, ushort itemId)
    {
        ServerStoreItems(client, ImmutableArray.Create(itemId), operationId: null);
    }

    internal void ServerStoreBatch(Client client, StoreBatchRequest request)
    {
        ServerStoreItems(client, request.ItemIds, request.OperationId);
    }

    private void ServerStoreItems(Client client, ImmutableArray<ushort> itemIds, ulong? operationId)
    {
        if (client.Character is not { } character ||
            itemInventory is not { } inventory ||
            itemContainer == null)
        {
            return;
        }

        if (!character.CanAccessInventory(inventory, CharacterInventory.AccessLevel.AllowBotsAndPets))
        {
            SyncItemCount();
            inventory.CreateNetworkEvent();
            return;
        }

        if (itemIds.IsDefaultOrEmpty || itemIds.Length > 1024) { return; }

        if (operationId is { } id)
        {
            if (lastStoreOperationIds.TryGetValue(client, out var state) && id <= state.LastOperationId)
            {
                return;
            }
            lastStoreOperationIds.AddOrUpdate(client, new StoreOperationState { LastOperationId = id });
        }

        HashSet<Inventory> sourceInventories = new();
        foreach (ushort itemId in itemIds.Distinct())
        {
            if (IsStackFull) { break; }
            if (TryServerStoreItem(client, itemId) is { } sourceInventory)
            {
                sourceInventories.Add(sourceInventory);
            }
        }

        SyncItemCount();
        inventory.CreateNetworkEvent();
        foreach (Inventory sourceInventory in sourceInventories)
        {
            sourceInventory.CreateNetworkEvent();
        }
    }

    private Inventory? TryServerStoreItem(Client client, ushort itemId)
    {
        if (client.Character is not { } character || itemInventory is not { } inventory) { return null; }
        if (IsStackFull) { return null; }
        if (Entity.FindEntityByID(itemId) is not Item { Removed: false, IsInRemoveQueue: false } item) { return null; }

        ItemPrefab? expectedPrefab = itemType ?? GetStackedItem()?.Prefab;
        if (expectedPrefab == null || item.Prefab.Identifier != expectedPrefab.Identifier || SlotContains(item)) { return null; }
        if (!item.AllowedSlots.Any() || item.IsStuckInHandSlot || !inventory.CanBePutInSlot(item, slotIndex)) { return null; }
        if (item.GetComponent<Pickable>() is { IsAttached: true, PickingDone: false }) { return null; }
        if (item.GetComponent<Holdable>() is { } holdable && !holdable.CanBeDeattached()) { return null; }

        bool canAccess = item.CanClientAccess(client);
        if (!canAccess && item.PreviousParentInventory is { } previousParentInventory)
        {
            canAccess = character.CanAccessInventory(previousParentInventory,
                CharacterInventory.AccessLevel.AllowBotsAndPets);
        }
        if (!canAccess || !item.IsInteractable(character)) { return null; }

        Inventory? sourceInventory = item.ParentInventory ?? item.PreviousParentInventory;
        item.Drop(character, createNetworkEvent: false, setTransform: false);
        item.PreviousParentInventory ??= sourceInventory;

        if (!inventory.TryPutItem(item, slotIndex, allowSwapping: false, allowCombine: false,
                user: character, createNetworkEvent: false))
        {
            if (sourceInventory?.TryPutItem(item, character, createNetworkEvent: false) != true)
            {
                item.Drop(character, createNetworkEvent: true, setTransform: true);
            }
            return sourceInventory;
        }

        return sourceInventory;
    }
}
