using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.CompilerServices;

namespace ItemIOFramework;

/// <summary>
/// 服务端对客户端批量请求的处理：放入与取出的校验、执行，以及按客户端保存的状态。
/// </summary>
public partial class ConditionStorage
{
    /// <summary>单个物品在批量放入中的处理结果，用于诊断日志统计。</summary>
    private enum StoreItemOutcome
    {
        None,

        /// <summary>原版路径已经把这个物品放进了目标槽位。</summary>
        AlreadyInSlot,

        /// <summary>原版路径已经把这个物品压缩进了存储组件的计数。</summary>
        Absorbed,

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

    private readonly record struct StoreItemResult(StoreItemOutcome Outcome, Inventory? SourceInventory)
    {
        /// <summary>原版路径已经处理过这个物品：不计入拒绝，也不需要校正客户端。</summary>
        public bool IsSkipped => Outcome is StoreItemOutcome.AlreadyInSlot or StoreItemOutcome.Absorbed;
    }

    /// <summary>区分两类批量请求的去重状态。</summary>
    private enum BatchKind
    {
        Store,
        Take
    }

    // 弱引用避免持有断线客户端
    private readonly ConditionalWeakTable<Client, OperationState> clientStates = [];

    private sealed class OperationState
    {
        // 可靠通道保证同客户端消息按序到达，所以每种请求只需要记最近一次
        public uint LastStoreOperationId;

        public uint LastTakeOperationId;

        // 该客户端对堆叠库存的声明分片。声明会被原版拆成多条消息，
        // 全部槽位到齐并比较之后清空，数组按客户端复用，避免每次声明都重新分配。
        public List<ushort>[]? ClaimBuffer;
    }

    /// <summary>
    /// 取出该客户端正在发送的库存声明缓冲；第一次收到时按库存槽位数创建。
    /// </summary>
    /// <remarks>
    /// 库存声明会被原版按每条消息 128 个物品拆分。中途的片段不能拿来比较，
    /// 必须保留已收到的槽位，直到所有槽位到齐。
    /// </remarks>
    internal List<ushort>[] GetClaimBuffer(Client client, int capacity)
    {
        // 状态对象按客户端复用，只有第一次请求或容量变化时才分配
        OperationState state = clientStates.GetValue(client, static _ => new OperationState());
        if (state.ClaimBuffer is not { } buffer || buffer.Length != capacity)
        {
            buffer = new List<ushort>[capacity];
            state.ClaimBuffer = buffer;
        }
        return buffer;
    }

    internal void ReleaseClaimBuffer(Client client)
    {
        if (clientStates.TryGetValue(client, out OperationState? state) && state.ClaimBuffer is { } buffer)
        {
            Array.Clear(buffer);
        }
    }

    internal void ServerTakeItems(Client client, BatchRequest request)
    {
        if (!TryBeginBatch(client, request.ItemIds, BatchKind.Take, request.OperationId, out var character, out var inventory))
        {
            return;
        }

        int requestedCount = 0;
        int appliedCount = 0;
        HashSet<ushort>? seenItemIds = request.ItemIds.Length > 1 ? [] : null;
        foreach (ushort itemId in request.ItemIds)
        {
            if (seenItemIds != null && !seenItemIds.Add(itemId)) { continue; }
            requestedCount++;
            if (Entity.FindEntityByID(itemId) is not Item item) { continue; }
            // 物品已经离开槽位说明原版库存事件先到并处理完了，这次请求不需要再动它。
            if (!SlotContains(item)) { continue; }
            if (!item.IsInteractable(character) || !item.CanClientAccess(client)) { continue; }

            // 丢弃会触发移除补丁，服务端在这里补回一个代表物品并递减数量。
            // 不让原版为每个物品单独创建库存事件，整批结束时统一同步一次；
            // 落地物品的位置仍然需要立刻同步给客户端。
            item.Drop(character, createNetworkEvent: false, setTransform: true);
            item.PositionUpdateInterval = 0.0f;
            appliedCount++;
        }

        // 客户端对每个请求都做过本地预测，被跳过的请求要用权威数量校正回去。
        SyncItemCount(force: appliedCount != requestedCount);
        inventory.CreateNetworkEvent();
    }

    /// <summary>
    /// 批量请求的统一前置校验：目标库存可访问、批次长度合法、操作编号未重复。
    /// </summary>
    /// <remarks>
    /// 拒绝时仍然回发权威数量与库存状态，客户端已经显示的本地预测值需要被校正。
    /// </remarks>
    private bool TryBeginBatch(Client client, ushort[] itemIds, BatchKind kind, uint operationId,
        [NotNullWhen(true)] out Character? character, [NotNullWhen(true)] out ItemInventory? inventory)
    {
        character = null;
        inventory = null;

        if (client.Character is not { } clientCharacter || itemInventory is not { } targetInventory)
        {
            return false;
        }

        if (itemIds.Length == 0 || itemIds.Length > BatchRequest.MaxBatchSize) { return false; }

        // 操作号必须先推进：被拒绝的批次重放时不能再触发一次全量校正
        // 状态对象按客户端复用，只有第一次请求才分配
        OperationState state = clientStates.GetValue(client, static _ => new OperationState());
        ref uint lastOperationId = ref kind == BatchKind.Store
            ? ref state.LastStoreOperationId
            : ref state.LastTakeOperationId;
        if (operationId <= lastOperationId) { return false; }
        lastOperationId = operationId;

        if (!clientCharacter.CanAccessInventory(targetInventory, CharacterInventory.AccessLevel.AllowBotsAndPets))
        {
            SyncItemCount(force: true);
            targetInventory.CreateNetworkEvent();
            // 整批被拒绝时客户端已经把这些物品从来源库存移走了，来源库存同样要回发权威状态
            SyncRejectedSources(itemIds, targetInventory);
            return false;
        }

        character = clientCharacter;
        inventory = targetInventory;
        return true;
    }

    /// <summary>
    /// 校验并逐个提交物品，最后一次性同步数量、目标库存和相关源库存。
    /// </summary>
    /// <remarks>
    /// 物品 ID 按客户端放入顺序处理，保证空箱首批请求先填充代表物品再压缩剩余物品。
    /// 原版路径可能先到并把其中一些物品放进了目标槽位，这些物品按跳过处理：
    /// 它们不是拒绝，不告警，也不需要强制校正客户端。
    /// </remarks>
    internal void ServerStoreItems(Client client, ushort[] itemIds, uint operationId)
    {
        if (itemContainer == null) { return; }

        if (!TryBeginBatch(client, itemIds, BatchKind.Store, operationId, out var character, out var inventory))
        {
            return;
        }

        int countBefore = currentItemCount;
        int acceptedCount = 0;
        int skippedCount = 0;
        int processedCount = 0;
        // 正常路径上不会出现拒绝，字典只在第一次拒绝时才分配
        Dictionary<StoreItemOutcome, int>? rejections = null;
        List<ushort>? rejectedItemIds = null;
        List<Inventory> sourceInventories = [];
        HashSet<ushort>? seenItemIds = itemIds.Length > 1 ? [] : null;
        foreach (ushort itemId in itemIds)
        {
            if (seenItemIds != null && !seenItemIds.Add(itemId)) { continue; }
            processedCount++;
            StoreItemResult result = TryServerStoreItem(client, character, inventory, itemId);
            if (result.SourceInventory is { } sourceInventory && !sourceInventories.Contains(sourceInventory))
            {
                sourceInventories.Add(sourceInventory);
            }
            if (result.Outcome == StoreItemOutcome.None)
            {
                acceptedCount++;
            }
            else if (result.IsSkipped)
            {
                skippedCount++;
            }
            else
            {
                rejections ??= [];
                rejections.TryGetValue(result.Outcome, out int rejectionCount);
                rejections[result.Outcome] = rejectionCount + 1;
                rejectedItemIds ??= [];
                if (rejectedItemIds.Count < 8) { rejectedItemIds.Add(itemId); }
            }
        }

        // 被拒绝的物品客户端已经本地压缩过，权威数量必须重新下发才能校正回去。
        SyncItemCount(force: rejections != null);
        // 全部物品都被原版路径处理过时目标库存没有变化，不需要再多发一次库存事件
        if (acceptedCount > 0 || rejections != null)
        {
            inventory.CreateNetworkEvent();
        }
        foreach (Inventory sourceInventory in sourceInventories)
        {
            // 箱间转移被拒绝时客户端已经本地预测了来源箱数量，需要强制回发来源箱的权威数量
            if (rejections != null) { ConditionStorage.GetFromInventory(sourceInventory)?.SyncItemCount(force: true); }
            sourceInventory.CreateNetworkEvent();
        }

        if (rejections != null)
        {
            string reasons = string.Join(", ", rejections.Select(pair => $"{pair.Key}x{pair.Value}"));
            string rejectedIds = rejectedItemIds is { } ids ? string.Join(",", ids) : string.Empty;
            Plugin.DebugConsole.AddWarning($"[ItemIO] StoreBatch op={operationId} client={client.Name} " +
                                    $"box={Item.Prefab.Identifier}#{Item.ID} items={itemIds.Length} unique={processedCount} " +
                                    $"accepted={acceptedCount} skipped={skippedCount} rejected={reasons} rejectedIds=[{rejectedIds}] " +
                                    $"count={countBefore}->{currentItemCount} sources={sourceInventories.Count}");
        }
    }

    /// <summary>校验并移动单个物品；失败时尽量恢复到原库存，否则安全落地。</summary>
    /// <remarks>
    /// 空箱还没有物品类型，由第一个被接收的物品决定；
    /// 之后 <see cref="OnPutItemDone"/> 会把这个类型记在组件上，后续请求只接受同一种物品；
    /// 箱子取空后类型会被清掉，可以重新由下一次放入决定。
    /// </remarks>
    private StoreItemResult TryServerStoreItem(Client client, Character character, ItemInventory inventory, ushort itemId)
    {
        if (Entity.FindEntityByID(itemId) is not Item item)
        {
            return Reject(StoreItemOutcome.ItemMissing);
        }

        Item? stackedItem = GetStackedItem();
        // 空箱（槽位为空且计数为 0）不锁定物品类型，即使旧存档还留着过期的 itemType
        ItemPrefab? expectedPrefab = currentItemCount == 0 && stackedItem == null
            ? null
            : itemType ?? stackedItem?.Prefab;

        // 物品已经在目标槽位里，说明原版路径先处理了这次放入。
        // 类型不符的仍然要拒绝：强制写入会绕过放入补丁，物品类型可能已经陈旧，
        // 此时再把槽位里的异类物品当成"已处理"会让类型约束失效。
        if (SlotContains(item))
        {
            return expectedPrefab == null || item.Prefab.Identifier == expectedPrefab.Identifier
                ? Skip(StoreItemOutcome.AlreadyInSlot)
                : Reject(StoreItemOutcome.TypeMismatch);
        }

        if (item.Removed || item.IsInRemoveQueue)
        {
            // 已压缩的物品只是还在等删除队列处理，同样是原版路径先处理了这次放入。
            // 只有本箱子自己压缩的才算数：别的箱子压缩的物品必须照常拒绝并校正客户端。
            return ConditionStorageAbsorbedItems.AbsorbedBy(item, this)
                ? Skip(StoreItemOutcome.Absorbed)
                : Reject(item.Removed ? StoreItemOutcome.ItemRemoved : StoreItemOutcome.ItemQueuedForRemoval);
        }

        // 被拒绝的物品仍然留在来源库存里，而客户端已经把它移走了：
        // 必须回发来源库存的权威状态，否则两端会对物品在哪里各说各话。
        Inventory? rejectedSource = GetRejectedSource(item, inventory);

        // 跳过判定必须排在容量判定之前：原版路径先把物品放进去时计数可能刚好被填满，
        // 这些物品已经处理过，不能再被判成拒绝。
        if (IsStackFull) { return RejectFrom(StoreItemOutcome.StackFull, rejectedSource); }

        if (expectedPrefab != null && item.Prefab.Identifier != expectedPrefab.Identifier)
        {
            return RejectFrom(StoreItemOutcome.TypeMismatch, rejectedSource);
        }
        if (!item.AllowedSlots.Any() || item.IsStuckInHandSlot || !inventory.CanBePutInSlot(item, slotIndex))
        {
            return RejectFrom(StoreItemOutcome.SlotUnavailable, rejectedSource);
        }
        if (item.GetComponent<Pickable>() is { IsAttached: true, PickingDone: false })
        {
            return RejectFrom(StoreItemOutcome.PickupAttached, rejectedSource);
        }
        if (item.GetComponent<Holdable>() is { } holdable && !holdable.CanBeDeattached())
        {
            return RejectFrom(StoreItemOutcome.HoldableAttached, rejectedSource);
        }

        bool canAccess = item.CanClientAccess(client);
        if (!canAccess && item.PreviousParentInventory is { } previousParentInventory)
        {
            // 原版源库存事件可能先到并把物品丢到来源位置，此时按上一库存校验访问权。
            canAccess = character.CanAccessInventory(previousParentInventory,
                CharacterInventory.AccessLevel.AllowBotsAndPets);
        }
        if (!item.IsInteractable(character)) { return RejectFrom(StoreItemOutcome.NotInteractable, rejectedSource); }
        if (!canAccess) { return RejectFrom(StoreItemOutcome.NoAccess, rejectedSource); }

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
            return new StoreItemResult(StoreItemOutcome.SlotUnavailable, sourceInventory);
        }

        return new StoreItemResult(StoreItemOutcome.None, sourceInventory);
    }

    /// <summary>被拒绝的物品所在的来源库存；目标库存由批次末尾统一同步，不需要重复回发。</summary>
    private static Inventory? GetRejectedSource(Item item, Inventory targetInventory)
    {
        Inventory? source = item.ParentInventory ?? item.PreviousParentInventory;
        return ReferenceEquals(source, targetInventory) ? null : source;
    }

    /// <summary>整批被拒绝时回发客户端已经移走的物品所在库存，并强制同步来源箱数量。</summary>
    private static void SyncRejectedSources(ushort[] itemIds, Inventory targetInventory)
    {
        List<Inventory>? sources = null;
        foreach (ushort itemId in itemIds)
        {
            if (Entity.FindEntityByID(itemId) is not Item item) { continue; }

            Inventory? source = GetRejectedSource(item, targetInventory);
            if (source == null) { continue; }

            sources ??= [];
            if (!sources.Contains(source)) { sources.Add(source); }
        }

        if (sources == null) { return; }

        foreach (Inventory source in sources)
        {
            ConditionStorage.GetFromInventory(source)?.SyncItemCount(force: true);
            source.CreateNetworkEvent();
        }
    }

    private static StoreItemResult Reject(StoreItemOutcome outcome) => new(outcome, null);

    private static StoreItemResult RejectFrom(StoreItemOutcome outcome, Inventory? sourceInventory) => new(outcome, sourceInventory);

    private static StoreItemResult Skip(StoreItemOutcome outcome) => new(outcome, null);
}
