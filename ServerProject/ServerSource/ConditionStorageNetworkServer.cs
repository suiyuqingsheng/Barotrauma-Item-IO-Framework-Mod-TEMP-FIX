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
    /// <summary>
    /// 注册批量与旧版单物品移入处理器，以及批量取出处理器。
    /// </summary>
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

    /// <summary>
    /// 处理旧版单物品移入请求，保留与旧客户端兼容。
    /// </summary>
    /// <param name="request">客户端发来的请求。</param>
    /// <param name="client">发起请求的客户端。</param>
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

    /// <summary>
    /// 处理当前客户端发送的批量移入请求。
    /// </summary>
    /// <param name="request">客户端发来的请求。</param>
    /// <param name="client">发起请求的客户端。</param>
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

    /// <summary>
    /// 处理当前客户端发送的批量取出请求。
    /// </summary>
    /// <param name="request">客户端发来的请求。</param>
    /// <param name="client">发起请求的客户端。</param>
    internal static void HandleTakeBatch(TakeBatchRequest request, Client client)
    {
        if (client.Character is not { } character) { return; }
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
    /// <summary>
    /// 单个物品未被服务端接收的原因，用于诊断日志统计。
    /// </summary>
    private enum StoreItemRejection
    {
        /// <summary>物品通过全部校验。</summary>
        None,

        /// <summary>实体 ID 不存在。</summary>
        ItemMissing,

        /// <summary>物品已经被移除。</summary>
        ItemRemoved,

        /// <summary>物品已经进入删除队列。</summary>
        ItemQueuedForRemoval,

        /// <summary>物品类型不符或已经位于目标槽位。</summary>
        TypeMismatch,

        /// <summary>目标槽位或原版库存规则不允许放入。</summary>
        SlotUnavailable,

        /// <summary>物品仍附着在拾取来源上。</summary>
        PickupAttached,

        /// <summary>物品不允许从当前持有状态拆卸。</summary>
        HoldableAttached,

        /// <summary>客户端无权访问物品或来源库存。</summary>
        NoAccess,

        /// <summary>物品当前不可交互。</summary>
        NotInteractable,

        /// <summary>箱子计数已经达到上限。</summary>
        StackFull
    }

    /// <summary>
    /// 单个物品的服务端处理结果，以及需要同步的源库存。
    /// </summary>
    private readonly record struct StoreItemResult(StoreItemRejection Rejection, Inventory? SourceInventory);

    /// <summary>
    /// 每个客户端最近一次成功接收的操作编号；弱引用避免持有断线客户端。
    /// </summary>
    private readonly ConditionalWeakTable<Client, StoreOperationState> lastStoreOperationIds = [];

    /// <summary>
    /// 每个客户端最近一次成功接收的取出操作编号。
    /// </summary>
    private readonly ConditionalWeakTable<Client, StoreOperationState> lastTakeOperationIds = [];

    /// <summary>
    /// 单个客户端的批量操作编号状态。
    /// </summary>
    private sealed class StoreOperationState
    {
        /// <summary>
        /// 最近一次已接收的操作编号，可靠通道保证同客户端消息按序到达。
        /// </summary>
        public ulong LastOperationId;
    }

    /// <summary>
    /// 处理旧版单物品请求，不使用操作编号去重。
    /// </summary>
    /// <param name="client">发起请求的客户端。</param>
    /// <param name="itemId">要移入的物品实体 ID。</param>
    internal void ServerStoreItem(Client client, ushort itemId)
    {
        ServerStoreItems(client, [itemId], operationId: null);
    }

    /// <summary>
    /// 处理批量请求，并把操作编号交给统一提交流程。
    /// </summary>
    /// <param name="client">发起请求的客户端。</param>
    /// <param name="request">客户端发来的请求。</param>
    internal void ServerStoreBatch(Client client, StoreBatchRequest request)
    {
        ServerStoreItems(client, request.ItemIds, request.OperationId);
    }

    /// <summary>
    /// 处理批量取出请求，并把操作编号交给统一提交流程。
    /// </summary>
    /// <param name="client">发起请求的客户端。</param>
    /// <param name="request">客户端发来的请求。</param>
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
            // 保留原版的网络事件，让落地物品的位置立刻同步给客户端。
            item.Drop(character, createNetworkEvent: true, setTransform: true);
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
    /// <param name="client">发起请求的客户端。</param>
    /// <param name="itemIds">本次请求携带的物品 ID。</param>
    /// <param name="maxBatchSize">协议允许的单批物品数量上限。</param>
    /// <param name="operationId">客户端操作编号；旧版单物品请求没有编号，传 null。</param>
    /// <param name="lastOperationIds">该客户端最近一次已接收的操作编号。</param>
    /// <param name="character">发起请求的角色。</param>
    /// <param name="inventory">目标物品自身的库存。</param>
    /// <returns>可以继续处理这一批物品时返回 true。</returns>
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
    /// <param name="client">发起请求的客户端。</param>
    /// <param name="itemIds">本次请求携带的物品 ID。</param>
    /// <param name="operationId">客户端操作编号；旧版单物品请求没有编号，传 null。</param>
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

    /// <summary>
    /// 校验并移动单个物品；失败时尽量恢复到原库存，否则安全落地。
    /// </summary>
    /// <param name="client">发起请求的客户端。</param>
    /// <param name="character">发起请求的角色。</param>
    /// <param name="inventory">目标物品自身的库存。</param>
    /// <param name="itemId">要移入的物品实体 ID。</param>
    /// <returns>本次移入的结果，以及需要同步的源库存。</returns>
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
