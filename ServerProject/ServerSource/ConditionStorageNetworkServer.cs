using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.CompilerServices;

namespace ItemIOFramework;

/// <summary>
/// 服务端存储网络协议的注册与消息分发入口。
/// </summary>
internal static class ConditionStorageNetworkServer
{
    internal static void Register()
    {
        Plugin.GameNetwork.RegisterNetworkHeaders<ConditionStorageNetworkHeader>();
        Plugin.GameNetwork.RegisterHandler<ConditionStorageNetworkHeader, StoreItemRequest>(
            ConditionStorageNetworkHeader.StoreItem, HandleStoreItem);
        Plugin.GameNetwork.RegisterHandler<ConditionStorageNetworkHeader, StoreBatchRequest>(
            ConditionStorageNetworkHeader.StoreBatch, HandleStoreBatch);
        Plugin.GameNetwork.RegisterHandler<ConditionStorageNetworkHeader, TakeBatchRequest>(
            ConditionStorageNetworkHeader.TakeBatch, HandleTakeBatch);
    }

    /// <summary>处理旧版单物品移入请求，保留与旧客户端兼容。</summary>
    internal static void HandleStoreItem(StoreItemRequest request, Client client)
    {
        if (client.Character is null) { return; }
        if (Entity.FindEntityByID(request.ContainerId) is not Item { Removed: false } containerItem ||
            containerItem.GetComponent<ConditionStorage>() is not { } storage)
        {
            return;
        }

        storage.ServerStoreItem(client, request.ItemId);
    }

    internal static void HandleStoreBatch(StoreBatchRequest request, Client client)
    {
        if (client.Character is null) { return; }
        if (Entity.FindEntityByID(request.ContainerId) is not Item { Removed: false } containerItem ||
            containerItem.GetComponent<ConditionStorage>() is not { } storage)
        {
            return;
        }

        storage.ServerStoreBatch(client, request);
    }

    internal static void HandleTakeBatch(TakeBatchRequest request, Client client)
    {
        if (client.Character is null) { return; }
        if (Entity.FindEntityByID(request.ContainerId) is not Item { Removed: false } containerItem ||
            containerItem.GetComponent<ConditionStorage>() is not { } storage)
        {
            return;
        }

        storage.ServerTakeItems(client, request);
    }
}

public partial class ConditionStorage
{
    /// <summary>单个物品未被服务端接收的原因，用于诊断日志统计。</summary>
    private enum StoreItemRejection
    {
        None,
        ItemMissing,
        ItemRemoved,
        ItemQueuedForRemoval,
        TypeMismatch,
        SlotUnavailable,
        PickupAttached,
        HoldableAttached,
        NoAccess,
        NotInteractable,
        StackFull
    }

    private readonly record struct StoreItemResult(StoreItemRejection Rejection, Inventory? SourceInventory);

    // 弱引用避免持有断线客户端
    private readonly ConditionalWeakTable<Client, StoreOperationState> lastStoreOperationIds = [];

    private readonly ConditionalWeakTable<Client, StoreOperationState> lastTakeOperationIds = [];

    private sealed class StoreOperationState
    {
        // 可靠通道保证同客户端消息按序到达，所以只需要记最近一次
        public ulong LastOperationId;
    }

    internal void ServerStoreItem(Client client, ushort itemId)
    {
        ServerStoreItems(client, [itemId], operationId: null);
    }

    internal void ServerStoreBatch(Client client, StoreBatchRequest request)
    {
        ServerStoreItems(client, request.ItemIds, request.OperationId);
    }

    internal void ServerTakeItems(Client client, TakeBatchRequest request)
    {
        if (!TryBeginBatch(client, request.ItemIds, TakeBatchRequest.MaxBatchSize,
                request.OperationId, lastTakeOperationIds, out var character, out var inventory))
        {
            return;
        }

        foreach (ushort itemId in request.ItemIds.Distinct())
        {
            if (Entity.FindEntityByID(itemId) is not Item item) { continue; }
            // 物品已经离开槽位说明原版库存事件先到并处理完了，这次请求不需要再动它。
            if (!SlotContains(item)) { continue; }
            if (!item.IsInteractable(character) || !item.CanClientAccess(client)) { continue; }

            // 丢弃会触发移除补丁，服务端在这里补回一个代表物品并递减数量。
            // 不让原版为每个物品单独创建库存事件，整批结束时统一同步一次；
            // 落地物品的位置仍然需要立刻同步给客户端。
            item.Drop(character, createNetworkEvent: false, setTransform: true);
            item.PositionUpdateInterval = 0.0f;
        }

        SyncItemCount();
        inventory.CreateNetworkEvent();
    }

    /// <summary>
    /// 批量请求的统一前置校验：目标库存可访问、批次长度合法、操作编号未重复。
    /// </summary>
    /// <remarks>
    /// 拒绝时仍然回发权威数量与库存状态，客户端已经显示的本地预测值需要被校正。
    /// </remarks>
    private bool TryBeginBatch(Client client, ImmutableArray<ushort> itemIds, int maxBatchSize,
        ulong? operationId, ConditionalWeakTable<Client, StoreOperationState> lastOperationIds,
        [NotNullWhen(true)] out Character? character, [NotNullWhen(true)] out ItemInventory? inventory)
    {
        character = null;
        inventory = null;

        if (client.Character is not { } clientCharacter || itemInventory is not { } targetInventory)
        {
            return false;
        }

        if (!clientCharacter.CanAccessInventory(targetInventory, CharacterInventory.AccessLevel.AllowBotsAndPets))
        {
            SyncItemCount();
            targetInventory.CreateNetworkEvent();
            return false;
        }

        if (itemIds.IsDefaultOrEmpty || itemIds.Length > maxBatchSize) { return false; }

        if (operationId is { } id)
        {
            if (lastOperationIds.TryGetValue(client, out var state) && id <= state.LastOperationId)
            {
                return false;
            }
            lastOperationIds.AddOrUpdate(client, new StoreOperationState { LastOperationId = id });
        }

        character = clientCharacter;
        inventory = targetInventory;
        return true;
    }

    /// <summary>
    /// 校验并逐个提交物品，最后一次性同步数量、目标库存和相关源库存。
    /// </summary>
    /// <remarks>
    /// 物品 ID 按客户端放入顺序处理，保证空箱首批请求先填充 7 个代表物品再压缩剩余物品。
    /// 原版库存事件可能先到或后到，因此已经位于目标槽位的物品会被跳过，已压缩物品会被重放补丁拒绝。
    /// </remarks>
    private void ServerStoreItems(Client client, ImmutableArray<ushort> itemIds, ulong? operationId)
    {
        if (itemContainer == null) { return; }

        if (!TryBeginBatch(client, itemIds, StoreBatchRequest.MaxBatchSize,
                operationId, lastStoreOperationIds, out var character, out var inventory))
        {
            return;
        }

        int countBefore = currentItemCount;
        int acceptedCount = 0;
        Dictionary<StoreItemRejection, int> rejections = [];
        HashSet<Inventory> sourceInventories = [];
        foreach (ushort itemId in itemIds.Distinct())
        {
            StoreItemResult result = TryServerStoreItem(client, character, inventory, itemId);
            if (result.SourceInventory is { } sourceInventory)
            {
                sourceInventories.Add(sourceInventory);
            }
            if (result.Rejection == StoreItemRejection.None)
            {
                acceptedCount++;
            }
            else
            {
                rejections.TryGetValue(result.Rejection, out int rejectionCount);
                rejections[result.Rejection] = rejectionCount + 1;
            }
        }

        SyncItemCount();
        inventory.CreateNetworkEvent();
        foreach (Inventory sourceInventory in sourceInventories)
        {
            sourceInventory.CreateNetworkEvent();
        }

        if (rejections.Count > 0)
        {
            string reasons = string.Join(", ", rejections.Select(pair => $"{pair.Key}x{pair.Value}"));
            Plugin.DebugConsole.AddWarning($"[ItemIO] StoreBatch op={operationId} client={client.Name} " +
                                    $"items={itemIds.Length} accepted={acceptedCount} rejected={reasons} " +
                                    $"count={countBefore}->{currentItemCount}");
        }
    }

    /// <summary>校验并移动单个物品；失败时尽量恢复到原库存，否则安全落地。</summary>
    private StoreItemResult TryServerStoreItem(Client client, Character character, ItemInventory inventory, ushort itemId)
    {
        if (IsStackFull) { return new StoreItemResult(StoreItemRejection.StackFull, null); }
        if (Entity.FindEntityByID(itemId) is not Item item)
        {
            return new StoreItemResult(StoreItemRejection.ItemMissing, null);
        }
        if (item.Removed) { return new StoreItemResult(StoreItemRejection.ItemRemoved, null); }
        if (item.IsInRemoveQueue) { return new StoreItemResult(StoreItemRejection.ItemQueuedForRemoval, null); }

        ItemPrefab? expectedPrefab = itemType ?? GetStackedItem()?.Prefab;
        if (expectedPrefab == null || item.Prefab.Identifier != expectedPrefab.Identifier || SlotContains(item))
        {
            return new StoreItemResult(StoreItemRejection.TypeMismatch, null);
        }
        if (!item.AllowedSlots.Any() || item.IsStuckInHandSlot || !inventory.CanBePutInSlot(item, slotIndex))
        {
            return new StoreItemResult(StoreItemRejection.SlotUnavailable, null);
        }
        if (item.GetComponent<Pickable>() is { IsAttached: true, PickingDone: false })
        {
            return new StoreItemResult(StoreItemRejection.PickupAttached, null);
        }
        if (item.GetComponent<Holdable>() is { } holdable && !holdable.CanBeDeattached())
        {
            return new StoreItemResult(StoreItemRejection.HoldableAttached, null);
        }

        bool canAccess = item.CanClientAccess(client);
        if (!canAccess && item.PreviousParentInventory is { } previousParentInventory)
        {
            // 原版源库存事件可能先到并把物品丢到来源位置，此时按上一库存校验访问权。
            canAccess = character.CanAccessInventory(previousParentInventory,
                CharacterInventory.AccessLevel.AllowBotsAndPets);
        }
        if (!item.IsInteractable(character)) { return new StoreItemResult(StoreItemRejection.NotInteractable, null); }
        if (!canAccess) { return new StoreItemResult(StoreItemRejection.NoAccess, null); }

        Inventory? sourceInventory = item.ParentInventory ?? item.PreviousParentInventory;
        item.Drop(character, createNetworkEvent: false, setTransform: false);
        item.PreviousParentInventory ??= sourceInventory;

        if (!inventory.TryPutItem(item, slotIndex, allowSwapping: false, allowCombine: false,
                user: character, createNetworkEvent: false))
        {
            // 目标槽位在极短时间内发生变化时优先回滚，回滚失败则落地并触发原版状态同步。
            if (sourceInventory?.TryPutItem(item, character, createNetworkEvent: false) != true)
            {
                item.Drop(character, createNetworkEvent: true, setTransform: true);
            }
            return new StoreItemResult(StoreItemRejection.SlotUnavailable, sourceInventory);
        }

        return new StoreItemResult(StoreItemRejection.None, sourceInventory);
    }
}
