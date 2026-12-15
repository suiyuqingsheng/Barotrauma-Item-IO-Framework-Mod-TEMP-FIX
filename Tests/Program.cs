using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using ItemIOFramework;

var tests = new (string Name, Action Run)[]
{
    // 数量规划
    ("store plan ignores slots at or below the preserve count", StorePlanPreservesRepresentatives),
    ("store plan absorbs all excess items up to capacity", StorePlanAbsorbsExcess),
    ("store plan clamps absorption at max count", StorePlanClampsAtCapacity),
    ("take plan spawns only missing representatives", TakePlanSpawnsMissing),
    ("take plan never spends more than the stacked count", TakePlanClampsAtCount),

    // 客户端批量上报
    ("empty box batch includes representatives and absorbed items", EmptyBoxBatchIncludesAllPutItems),
    ("client splits pending batches at the protocol limit", ClientSplitsOversizedBatch),
    ("client handles one hundred consecutive compressions in one batch", ClientHandlesHighThroughput),
    ("client batches absorbed item ids until update", ClientBatchesAbsorbedItemIds),
    ("client update without pending items does not allocate", ClientUpdateWithoutPendingItemsDoesNotAllocate),

    // 服务端批量接收
    ("empty box batch remains correct when vanilla state arrives first", EmptyBoxBatchAfterVanillaState),
    ("server processes sixty-four items with one sync", ServerHandlesLargeBatch),
    ("server batch stores twenty items from seven representatives", ServerBatchStoresTwenty),
    ("server reports five non-interactable rejections", ServerReportsPartialRejection),
    ("server processes a store batch with one inventory sync", ServerProcessesStoreBatch),
    ("server ignores a repeated store operation id", ServerIgnoresRepeatedOperation),
    ("server ignores empty store batches", ServerIgnoresEmptyBatch),
    ("server rejects oversized store batches", ServerRejectsOversizedBatch),
    ("server corrects prediction when target access is denied", AccessDenialSendsCorrection),
    ("server corrects a take the client predicted but the server skipped", ServerCorrectsSkippedTake),
    ("server corrects a store the client predicted but the server rejected", ServerCorrectsRejectedStore),
    ("batch handlers ignore clients without a character", BatchHandlersIgnoreClientWithoutCharacter),

    // 库存补丁
    ("put patch rejects absorbed items on the server", PutPatchRejectsAbsorbedItem),
    ("put patch waits for the item to be present", PutPatchWaitsForActualInsert),
    ("remove patch waits for the item to leave the slot", RemovePatchWaitsForActualRemoval),
    ("absorbed items cannot be replayed into a server inventory", AbsorbedItemReplayIsRejected),

    // 压缩与取出补偿
    ("taking one representative spends one stacked item", TakeRepresentativeUsesPlan),
    ("client compression keeps the slot available for consecutive items", ClientCompressionSupportsConsecutiveItems),
    ("server compression increments the authoritative count", ServerCompressionIncrementsCount),
    ("bulk compression absorbs every excess representative", BulkCompressionAbsorbsAllExcess),
    ("unchanged counts do not schedule another sync", UnchangedCountDoesNotResync),
    ("count changed back within a frame does not resync", TransientCountChangeDoesNotResync),
    ("internal removal suppression is scoped to one item", InternalRemovalSuppressionIsScoped),
    ("removal without an item type does not inspect the slot", RemovalWithoutItemTypeSkipsSlotLookup),

    // 客户端预测边界
    ("client ignores a server driven removal", ClientIgnoresServerDrivenRemoval),
    ("client predicts a local take", ClientPredictsLocalTake),
    ("client take through drop consumes the marker once", ClientTakeThroughDropConsumesMarkerOnce),
    ("client take marker is consumed when unloading", ClientTakeMarkerIsConsumedWhenUnloading),
    ("client suppresses the box inventory claim", ClientSuppressesBoxInventoryClaim),
    ("server still sends the box inventory state", ServerStillSendsBoxInventoryState),
    ("client ignores a server driven put", ClientIgnoresServerDrivenPut),
    ("client clears metadata when the last representative is taken", ClientClearsMetadataWhenBoxEmptied),
    ("client compresses a local put", ClientCompressesLocalPut),

    // 客户端数量文字缓存
    ("count text is measured once while count and font stay the same", CountTextReusesMeasurementWhileUnchanged),
    ("count text is measured again when the count changes", CountTextRemeasuresWhenCountChanges),
    ("count text is measured again when the max count changes", CountTextRemeasuresWhenMaxCountChanges),
    ("count text is measured again when the font changes", CountTextRemeasuresWhenFontChanges),

    // 查询与事件边界
    ("missing container lookup is cached", MissingContainerLookupIsCached),
    ("count event clamps invalid saved values", CountEventClampsInvalidSavedValues),
    ("count events share one dedup key across count changes", CountEventsShareDedupKey),
    ("slot rejects mismatched conditions like vanilla", SlotRejectsMismatchedConditionLikeVanilla),
    ("store batch processes duplicate ids once", StoreBatchProcessesDuplicateIdsOnce),
    ("take batch processes duplicate ids once", TakeBatchProcessesDuplicateIdsOnce),
    ("store and take operation ids remain independent", StoreAndTakeOperationIdsRemainIndependent),

    // 服务端库存声明
    ("claim matching the authoritative state is dropped without correction", ClaimMatchingStateIsDropped),
    ("claim differing from the authoritative state is corrected once", ClaimMismatchIsCorrectedOnce),
    ("chunked claim is ignored until every slot has arrived", ChunkedClaimWaitsForEverySlot),
    ("chunked claim is corrected once when the last chunk mismatches", ChunkedClaimCorrectsOnceOnLastChunk),
    ("claim buffer is released after a complete claim", ClaimBufferIsReleasedAfterComplete),
    ("claim buffer array reuse does not allocate after completion", ClaimBufferArrayReuseDoesNotAllocate),
    ("claim buffer is recreated when capacity changes", ClaimBufferIsRecreatedWhenCapacityChanges),
    ("claims for inventories without storage reach vanilla", ClaimWithoutStorageReachesVanilla),

    // 新箱子、原版先到的物品与满箱
    ("fresh box accepts its first store and locks the item type", FreshBoxAcceptsFirstStore),
    ("empty box clears its locked item type and accepts a new one", EmptyBoxClearsLockedItemType),
    ("empty box ignores a stale saved item type", EmptyBoxIgnoresStaleSavedItemType),
    ("fresh box decides its type with the first item of a mixed batch", FreshBoxMixedBatch),
    ("fresh box stores eight items as seven representatives and one count", FreshBoxStoresEight),
    ("items already in the slot are skipped without warning or correction", VanillaFirstItemsAreSkipped),
    ("absorbed items reported again are skipped without warning", AbsorbedItemsAreSkipped),
    ("items absorbed by another box are rejected and corrected", ForeignAbsorbedItemsAreRejected),
    ("a foreign type already in the slot is still rejected", ForeignTypeAlreadyInSlotIsRejected),
    ("full box skips items the vanilla path already handled", FullBoxSkipsVanillaHandledItems),
    ("loading a save restores every stored entity", LoadingRestoresEveryStoredEntity),
    ("full box reports no room to the vanilla prefab queries", FullBoxReportsNoRoomToVanillaQueries),
    ("full box refuses another entity in the vanilla slot check", FullBoxRefusesVanillaPut),
    ("full box still places its representatives one by one", FullBoxPlacesRepresentatives),
    ("boxes below the limit keep accepting vanilla puts", BoxBelowLimitAcceptsVanillaPut),

    // 服务端单物品校验
    ("server rejects attached pickups", ServerRejectsAttachedPickup),
    ("server rejects items that cannot be deattached", ServerRejectsAttachedHoldable),
    ("server moves an authorized item and syncs both inventories", ServerMovesAuthorizedItem),
    ("server accepts an item already dropped by source synchronization", ServerAcceptsPreviouslyDroppedItem),
    ("server rejects a removed item", ServerRejectsRemovedItem),
    ("server rejects an item queued for removal", ServerRejectsQueuedItem),
    ("server rejects a different item prefab", ServerRejectsDifferentPrefab),
    ("server rejects access to the target inventory", ServerRejectsTargetAccess),
    ("server rejects an item the character cannot interact with", ServerRejectsInteractAccess),
    ("server syncs the source inventory when a store is rejected", ServerSyncsSourceInventoryOnRejection),
    ("skipped store batch does not send target inventory event", SkippedStoreDoesNotSendTargetInventoryEvent),
    ("server rejects a full stack without dropping the item", ServerRejectsFullStack),
    ("server rejects a full target slot without dropping the item", ServerRejectsTargetSlot),

    // 入箱工具
    ("push collects only boxes that already hold items", PushCollectsOnlyFilledBoxes),
    ("push collection puts empty boxes after filled ones when included", PushCollectsEmptyBoxesLast),
    ("output collection descends into other containers before the container", OutputCollectionDescendsIntoContainers),
    ("push keeps the item in place when the box refuses it", PushKeepsItemWhenBoxRefuses),
    ("push collects a box held in two slots only once", PushCollectsDuplicateHeldBoxOnce),
    ("transfer button ignores empty boxes", TransferButtonIgnoresEmptyBox),
    ("push never puts a box inside another box", PushSkipsBoxItems),
    ("push with a user registers the local take from the source box", PushRegistersLocalTakeWhenUserIsPassed),
    ("push without a user does not register a local take", PushWithoutUserDoesNotRegisterLocalTake),
    ("transfer only queues a server request on a networked client", TransferQueuesRequestWithoutMovingItems),
    ("transfer moves the item directly when not a networked client", TransferMovesItemsDirectly),
    ("transfer skips boxes that cannot hold the item", TransferSkipsBoxesThatCannotHoldTheItem),

    // 修复回归与补丁路径
    ("box transfer predicts source but only sends the target batch", BoxTransferSendsOnlyTargetBatch),
    ("rejected cross-box store force syncs the source box count", RejectedCrossBoxStoreSyncsSourceCount),
    ("update defers deactivation until the post-update flush", UpdateDefersDeactivationUntilPostUpdate),
    ("absorbed auto-slot put returns false", AbsorbedAutoPutIsRejected),
    ("swapping a box in the target slot is blocked", SwappingBoxInSlotIsBlocked),
    ("client event read applies state and ignores stale events", ClientEventReadAppliesStateAndIgnoresStale),
    ("server event write writes live state and clamps count and quality", ServerEventWriteClampsCountAndQuality),
    ("deconstructor prefix pushes products into linked boxes", DeconstructorPrefixPushesIntoLinkedBox),
    ("fabricator overlay highlights boxes containing missing ingredients", FabricatorOverlayHighlightsBox),
    ("merge stacks prefix pushes loose items into boxes", MergeStacksPrefixPushesIntoBox),
    ("merge stacks prefix ignores empty boxes", MergeStacksPrefixIgnoresEmptyBoxes),
    ("slot tooltip includes the stored count", SlotTooltipIncludesStoredCount)
};

var failed = 0;
foreach (var test in tests)
{
    try
    {
        test.Run();
        Console.WriteLine($"PASS {test.Name}");
    }
    catch (Exception exception)
    {
        failed++;
        Console.Error.WriteLine($"FAIL {test.Name}: {exception}");
    }
}

if (failed > 0)
{
    Environment.Exit(1);
}

Console.WriteLine($"All {tests.Length} tests passed.");

#region 数量规划

static void StorePlanPreservesRepresentatives()
{
    Assert.Equal(0, ConditionStorageState.PlanStore(10, 1024, 6, 7));
    Assert.Equal(0, ConditionStorageState.PlanStore(10, 1024, 7, 7));
}

static void StorePlanAbsorbsExcess()
{
    Assert.Equal(3, ConditionStorageState.PlanStore(10, 1024, 10, 7));
}

static void StorePlanClampsAtCapacity()
{
    Assert.Equal(2, ConditionStorageState.PlanStore(1022, 1024, 10, 7));
    Assert.Equal(0, ConditionStorageState.PlanStore(1024, 1024, 10, 7));
}

static void TakePlanSpawnsMissing()
{
    Assert.Equal(9, ConditionStorageState.PlanTake(10, 6, 7));
    Assert.Equal(10, ConditionStorageState.PlanTake(10, 7, 7));
}

static void TakePlanClampsAtCount()
{
    Assert.Equal(0, ConditionStorageState.PlanTake(1, 0, 7));
    Assert.Equal(9, ConditionStorageState.PlanTake(10, 0, 7));
}

#endregion

#region 客户端批量上报

static void EmptyBoxBatchIncludesAllPutItems()
{
    var network = SetupClient();
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;

    for (ushort id = 100; id < 132; id++)
    {
        var item = CreateItem(storage, id);
        inventory.Items.Add(item);
        item.ParentInventory = inventory;
        storage.OnPutItemDone(item, trackForNetwork: true);
    }

    Assert.Equal(25, storage.currentItemCount);
    Assert.Equal(7, inventory.Items.Count);
    storage.Update(0.0f, new Camera());
    var request = Assert.Single(network.Sent);
    var data = Assert.IsType<BatchRequest>(request.Data);
    Assert.Equal(32, data.ItemIds.Length);
    Assert.Equal((ushort)100, data.ItemIds[0]);
    Assert.Equal((ushort)131, data.ItemIds[^1]);
}

static void ClientSplitsOversizedBatch()
{
    var network = SetupClient();
    var storage = CreateStorage();
    typeof(ConditionStorage).GetProperty("maxItemCount")!.SetValue(storage, 2048);
    var inventory = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);

    for (int i = 0; i < 1100; i++)
    {
        var item = CreateItem(storage, (ushort)(1000 + i));
        inventory.Items.Add(item);
        item.ParentInventory = inventory;
        storage.OnPutItemDone(item, trackForNetwork: true);
    }

    storage.Update(0.0f, new Camera());

    Assert.Equal(3, network.Sent.Count);
    Assert.Equal(BatchRequest.MaxBatchSize, Assert.IsType<BatchRequest>(network.Sent[0].Data).ItemIds.Length);
    Assert.Equal(BatchRequest.MaxBatchSize, Assert.IsType<BatchRequest>(network.Sent[1].Data).ItemIds.Length);
    Assert.Equal(76, Assert.IsType<BatchRequest>(network.Sent[2].Data).ItemIds.Length);
    Assert.Equal(1U, Assert.IsType<BatchRequest>(network.Sent[0].Data).OperationId);
    Assert.Equal(2U, Assert.IsType<BatchRequest>(network.Sent[1].Data).OperationId);
    Assert.Equal(3U, Assert.IsType<BatchRequest>(network.Sent[2].Data).OperationId);
}

static void ClientHandlesHighThroughput()
{
    var network = SetupClient();
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);

    for (int i = 0; i < 100; i++)
    {
        var item = CreateItem(storage, (ushort)(1000 + i));
        inventory.Items.Add(item);
        item.ParentInventory = inventory;
        storage.OnPutItemDone(item, trackForNetwork: true);
        Assert.Equal(7, inventory.Items.Count);
    }

    Assert.Equal(110, storage.currentItemCount);
    storage.Update(0.0f, new Camera());
    var request = Assert.Single(network.Sent);
    Assert.Equal(100, Assert.IsType<BatchRequest>(request.Data).ItemIds.Length);
}

static void ClientBatchesAbsorbedItemIds()
{
    var network = SetupClient();
    var storage = CreateStorage();
    var first = CreateItem(storage, 2);
    var second = CreateItem(storage, 3);

    storage.TestPut(first);
    storage.TestPut(second);
    Assert.Equal(0, network.Sent.Count);

    storage.Update(0.0f, new Camera());

    var request = Assert.Single(network.Sent);
    Assert.Equal("StoreBatch", request.Header.ToString());
    var data = Assert.IsType<BatchRequest>(request.Data);
    Assert.Equal(1, data.ContainerId);
    Assert.Equal(2, data.ItemIds.Length);
    Assert.Equal((ushort)2, data.ItemIds[0]);
    Assert.Equal((ushort)3, data.ItemIds[1]);
}

static void ClientUpdateWithoutPendingItemsDoesNotAllocate()
{
    SetupClient();
    var storage = CreateStorage();
    var camera = new Camera();

    // 预热一次，让被测方法完成编译
    storage.Update(0.0f, camera);

    long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
    for (int i = 0; i < 100; i++)
    {
        storage.Update(0.0f, camera);
    }
    long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

    Assert.Equal(0L, allocated);
}

#endregion

#region 服务端批量接收

static void EmptyBoxBatchAfterVanillaState()
{
    CreateServerContext(out var storage, out var source, out var target, out var first, out var client);
    Plugin.DebugConsole.Warnings.Clear();
    var ids = new List<ushort>();
    ids.Add(first.ID);
    for (ushort id = 3; id <= 33; id++)
    {
        var item = CreateItem(storage, id);
        source.Items.Add(item);
        item.ParentInventory = source;
        client.Character!.InteractableItems.Add(item);
        ids.Add(id);
    }

    for (int i = 0; i < 7; i++)
    {
        var item = source.Items[0];
        source.Items.RemoveAt(0);
        target.Items.Add(item);
        item.ParentInventory = target;
    }

    ConditionStorageNetworkServer.HandleStoreBatch(new BatchRequest(1, 1, ids.ToArray()), client);

    Assert.Equal(25, storage.currentItemCount);
    Assert.Equal(7, target.Items.Count);
    Assert.Equal(0, source.Items.Count);
    Assert.Equal((ushort)2, target.Items[0].ID);
    Assert.Equal((ushort)8, target.Items[6].ID);

    // 先到的 7 个是原版路径放进去的，不是被拒绝的请求
    Assert.Equal(0, Plugin.DebugConsole.Warnings.Count);
}

static void ServerHandlesLargeBatch()
{
    CreateServerContext(out var storage, out var source, out var target, out var first, out var client);
    var ids = new List<ushort>();
    ids.Add(first.ID);
    for (ushort id = 1000; id < 1064; id++)
    {
        var item = CreateItem(storage, id);
        source.Items.Add(item);
        item.ParentInventory = source;
        client.Character!.InteractableItems.Add(item);
        ids.Add(id);
    }

    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, ids.ToArray()), client);

    Assert.Equal(7, target.Items.Count);
    Assert.Equal(58, storage.currentItemCount);
    Assert.Equal(0, source.Items.Count);
    Assert.Equal(1, target.NetworkEventCount);
    Assert.Equal(1, source.NetworkEventCount);
    Assert.Equal(1, storage.SyncEventCount);
}

static void ServerBatchStoresTwenty()
{
    SetupServer();
    var storage = CreateStorage();
    var target = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    var source = new Inventory();
    var character = new Character();
    character.AccessibleInventories.Add(target);
    character.AccessibleInventories.Add(source);
    var ids = new List<ushort>();
    for (ushort id = 100; id < 120; id++)
    {
        var item = CreateItem(storage, id);
        source.Items.Add(item);
        item.ParentInventory = source;
        character.InteractableItems.Add(item);
        ids.Add(id);
    }
    var client = new Client { Character = character };

    ConditionStorageNetworkServer.HandleStoreBatch(new BatchRequest(1, 1, ids.ToArray()), client);

    Assert.Equal(30, storage.currentItemCount);
    Assert.Equal(7, target.Items.Count);
    Assert.Equal(0, source.Items.Count);
    Assert.Equal(1, storage.SyncEventCount);
}

static void ServerReportsPartialRejection()
{
    SetupServer();
    Plugin.DebugConsole.Warnings.Clear();
    var storage = CreateStorage();
    var target = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    var source = new Inventory();
    var character = new Character();
    character.AccessibleInventories.Add(target);
    character.AccessibleInventories.Add(source);
    var ids = new List<ushort>();
    for (ushort id = 100; id < 120; id++)
    {
        var item = CreateItem(storage, id);
        source.Items.Add(item);
        item.ParentInventory = source;
        if (id < 115) { character.InteractableItems.Add(item); }
        ids.Add(id);
    }
    var client = new Client { Character = character };

    ConditionStorageNetworkServer.HandleStoreBatch(new BatchRequest(1, 1, ids.ToArray()), client);

    Assert.Equal(25, storage.currentItemCount);
    Assert.Equal(5, source.Items.Count);
    var warning = Assert.Single(Plugin.DebugConsole.Warnings);
    Assert.True(warning.Contains("accepted=15"));
    Assert.True(warning.Contains("NotInteractablex5"));
}

static void ServerProcessesStoreBatch()
{
    CreateServerContext(out var storage, out var source, out var target, out var first, out var client);
    var second = CreateItem(storage, 3);
    source.Items.Add(second);
    second.ParentInventory = source;
    client.Character!.InteractableItems.Add(second);
    var request = new BatchRequest(1, 1, new[] { first.ID, second.ID });

    ConditionStorageNetworkServer.HandleStoreBatch(request, client);

    Assert.True(target.Items.Contains(first));
    Assert.True(target.Items.Contains(second));
    Assert.Equal(0, source.Items.Count);
    Assert.Equal(1, target.NetworkEventCount);
    Assert.Equal(1, source.NetworkEventCount);
    Assert.Equal(1, storage.SyncEventCount);
}

static void ServerIgnoresRepeatedOperation()
{
    CreateServerContext(out var storage, out var source, out var target, out var first, out var client);
    var second = CreateItem(storage, 3);
    source.Items.Add(second);
    second.ParentInventory = source;
    client.Character!.InteractableItems.Add(second);
    var request = new BatchRequest(7, 1, new[] { first.ID });

    ConditionStorageNetworkServer.HandleStoreBatch(request, client);
    ConditionStorageNetworkServer.HandleStoreBatch(new BatchRequest(7, 1,
        new[] { first.ID, second.ID }), client);

    Assert.True(target.Items.Contains(first));
    Assert.False(target.Items.Contains(second));
    Assert.True(source.Items.Contains(second));
    Assert.Equal(1, target.NetworkEventCount);
}

static void ServerIgnoresEmptyBatch()
{
    CreateServerContext(out var storage, out _, out var target, out _, out var client);

    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, []), client);

    Assert.Equal(0, storage.SyncEventCount);
    Assert.Equal(0, target.NetworkEventCount);
}

static void ServerRejectsOversizedBatch()
{
    CreateServerContext(out var storage, out _, out var target, out _, out var client);
    var ids = Enumerable.Repeat((ushort)0, BatchRequest.MaxBatchSize + 1).ToArray();

    ConditionStorageNetworkServer.HandleStoreBatch(new BatchRequest(1, 1, ids), client);

    Assert.Equal(0, storage.SyncEventCount);
    Assert.Equal(0, target.NetworkEventCount);
}

static void AccessDenialSendsCorrection()
{
    CreateServerContext(out var storage, out _, out var target, out var first, out var client);
    client.Character!.AccessibleInventories.Remove(target);

    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, new[] { first.ID }), client);

    Assert.Equal(1, storage.SyncEventCount);
    Assert.Equal(1, target.NetworkEventCount);
}

static void ServerCorrectsSkippedTake()
{
    CreateServerContext(out var storage, out _, out _, out var item, out var client);
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    storage.Update(0.0f, new Camera());
    int syncBefore = storage.SyncEventCount;

    // 物品不在堆叠槽位里，服务端会跳过这次取出，但客户端已经做过本地预测。
    ConditionStorageNetworkServer.HandleTakeBatch(
        new BatchRequest(1, 1, new[] { item.ID }), client);

    Assert.Equal(syncBefore + 1, storage.SyncEventCount);
}

static void ServerCorrectsRejectedStore()
{
    CreateServerContext(out var storage, out _, out _, out var item, out var client);
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    storage.Update(0.0f, new Camera());
    int syncBefore = storage.SyncEventCount;
    client.Character!.InteractableItems.Clear();

    // 物品无法交互，服务端会拒绝这次放入，但客户端已经本地压缩过。
    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, new[] { item.ID }), client);

    Assert.Equal(syncBefore + 1, storage.SyncEventCount);
}

static void BatchHandlersIgnoreClientWithoutCharacter()
{
    SetupServer();
    var storage = CreateStorage();
    var target = storage.itemInventory!;
    var item = CreateItem(storage, 2);
    target.Items.Add(item);
    item.ParentInventory = target;
    var client = new Client();

    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, new[] { item.ID }), client);
    ConditionStorageNetworkServer.HandleTakeBatch(
        new BatchRequest(1, 1, new[] { item.ID }), client);

    Assert.True(target.Items.Contains(item));
    Assert.Equal(0, storage.currentItemCount);
    Assert.Equal(0, storage.SyncEventCount);
    Assert.Equal(0, target.NetworkEventCount);
}

#endregion

#region 库存补丁

static void PutPatchRejectsAbsorbedItem()
{
    SetupServer();
    var storage = CreateStorage();
    var item = CreateItem(storage, 2);
    ConditionStorageAbsorbedItems.Mark(item, storage);

    bool run = InventoryPatches.PutItemPatch.Prefix(storage.itemInventory!, 0, item, out var state);

    Assert.False(run);
    Assert.True(state is null);
}

static void PutPatchWaitsForActualInsert()
{
    SetupServer();
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    var item = CreateItem(storage, 20);

    bool run = InventoryPatches.PutItemPatch.Prefix(inventory, 0, item, out var state);
    Assert.True(run);
    InventoryPatches.PutItemPatch.Postfix(inventory, 0, item, true, state);
    Assert.Equal(10, storage.currentItemCount);

    inventory.Items.Add(item);
    item.ParentInventory = inventory;
    InventoryPatches.PutItemPatch.Postfix(inventory, 0, item, true, state);
    Assert.Equal(11, storage.currentItemCount);
}

static void RemovePatchWaitsForActualRemoval()
{
    SetupServer();
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    var item = inventory.Items[0];

    // 物品还没离开槽位时，补丁的后置处理不能做取出补偿
    InventoryPatches.RemoveItemPatch.Prefix(inventory, out var state, item);
    Assert.True(state is not null);
    InventoryPatches.RemoveItemPatch.Postfix(item, state);
    Assert.Equal(10, storage.currentItemCount);

    // 物品真正离开槽位后才补偿
    inventory.RemoveItem(item);
    Assert.Equal(9, storage.currentItemCount);
}

static void AbsorbedItemReplayIsRejected()
{
    SetupServer();
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    var absorbed = CreateItem(storage, 20);
    inventory.Items.Add(absorbed);
    absorbed.ParentInventory = inventory;

    storage.OnPutItemDone();

    Assert.True(ConditionStorageAbsorbedItems.Contains(absorbed));
    Assert.False(ConditionStorageAbsorbedItems.CanPutOnServer(absorbed));
    GameMain.NetworkMember = new NetworkMember { IsClient = true };
    Assert.True(ConditionStorageAbsorbedItems.CanPutOnServer(absorbed));
}

#endregion

#region 压缩与取出补偿

static void TakeRepresentativeUsesPlan()
{
    SetupServer();
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    int spawnsBefore = Entity.Spawner.SpawnQueueCount;

    inventory.RemoveItem(inventory.Items[0]);

    Assert.Equal(9, storage.currentItemCount);
    Assert.Equal(spawnsBefore + 1, Entity.Spawner.SpawnQueueCount);
}

static void ClientCompressionSupportsConsecutiveItems()
{
    var network = SetupClient();
    var storage = CreateStorage();
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);

    for (ushort id = 20; id <= 21; id++)
    {
        var item = CreateItem(storage, id);
        storage.itemInventory!.Items.Add(item);
        item.ParentInventory = storage.itemInventory;

        storage.OnPutItemDone(item, trackForNetwork: true);

        Assert.Equal(11 + id - 20, storage.currentItemCount);
        Assert.Equal(7, storage.itemInventory.Items.Count);
    }

    storage.Update(0.0f, new Camera());
    var request = Assert.Single(network.Sent);
    var data = Assert.IsType<BatchRequest>(request.Data);
    Assert.Equal(2, data.ItemIds.Length);
    Assert.Equal((ushort)20, data.ItemIds[0]);
    Assert.Equal((ushort)21, data.ItemIds[1]);
}

static void ServerCompressionIncrementsCount()
{
    var network = SetupServer();
    var storage = CreateStorage();
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    var item = CreateItem(storage, 20);
    storage.itemInventory!.Items.Add(item);
    item.ParentInventory = storage.itemInventory;

    storage.OnPutItemDone();

    Assert.Equal(11, storage.currentItemCount);
    Assert.Equal(7, storage.itemInventory.Items.Count);
    Assert.Equal(0, network.Sent.Count);
}

static void BulkCompressionAbsorbsAllExcess()
{
    SetupServer();
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    var excess = new List<Item>();
    for (ushort id = 20; id <= 22; id++)
    {
        var item = CreateItem(storage, id);
        inventory.Items.Add(item);
        item.ParentInventory = inventory;
        excess.Add(item);
    }

    storage.OnPutItemDone();

    Assert.Equal(13, storage.currentItemCount);
    Assert.Equal(7, inventory.Items.Count);
    foreach (Item item in excess)
    {
        Assert.True(item.IsInRemoveQueue);
        Assert.False(inventory.Items.Contains(item));
    }
}

static void UnchangedCountDoesNotResync()
{
    SetupServer();
    var storage = CreateStorage();
    storage.currentItemCount = 10;
    storage.ConditionStacked = float.NaN;

    storage.Update(0.0f, new Camera());
    storage.Update(0.0f, new Camera());
    storage.currentItemCount = 10;
    storage.Update(0.0f, new Camera());
    Assert.Equal(1, storage.SyncEventCount);

    storage.currentItemCount = 11;
    storage.Update(0.0f, new Camera());
    Assert.Equal(2, storage.SyncEventCount);
}

static void TransientCountChangeDoesNotResync()
{
    SetupServer();
    var storage = CreateStorage();
    storage.currentItemCount = 10;
    storage.Update(0.0f, new Camera());
    Assert.Equal(1, storage.SyncEventCount);

    // 同一帧内改了又改回去，数量没有变化，不需要再发事件
    storage.currentItemCount = 11;
    storage.currentItemCount = 10;
    storage.Update(0.0f, new Camera());

    Assert.Equal(1, storage.SyncEventCount);
}

static void InternalRemovalSuppressionIsScoped()
{
    var storage = CreateStorage();
    var first = CreateItem(storage, 2);
    var second = CreateItem(storage, 3);

    storage.MarkInternalRemoval(first);
    Assert.True(storage.TryConsumeInternalRemoval(first));
    Assert.False(storage.TryConsumeInternalRemoval(first));
    Assert.False(storage.TryConsumeInternalRemoval(second));
}

static void RemovalWithoutItemTypeSkipsSlotLookup()
{
    SetupServer();
    var storage = CreateStorage();
    storage.itemType = null;
    typeof(ConditionStorage).GetProperty("slotIndex")!.SetValue(storage, 1);

    storage.OnRemoveItemDone();

    Assert.Equal(0, storage.currentItemCount);
}

#endregion

#region 客户端预测边界

static void ClientIgnoresServerDrivenRemoval()
{
    SetupClient();
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    var item = inventory.Items[0];

    inventory.RemoveItem(item);

    Assert.Equal(10, storage.currentItemCount);
}

static void ClientPredictsLocalTake()
{
    SetupClient();
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    var item = inventory.Items[0];

    storage.OnItemTaken(item);
    inventory.RemoveItem(item);

    Assert.Equal(9, storage.currentItemCount);
}

static void ClientTakeThroughDropConsumesMarkerOnce()
{
    SetupClient();
    var storage = CreateStorage();
    var box = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    var item = box.Items[0];

    var character = new Character();
    Character.Controlled = character;
    var destination = new Inventory();

    // 原版取出路径：写入目标库存前先丢弃物品，丢弃补丁在此时登记本地取出。
    destination.TryPutItem(item, character);

    Assert.Equal(9, storage.currentItemCount);
    Assert.True(destination.Items.Contains(item));

    // 标记只能消费一次：物品回到箱子后，服务端移除它不能再被当成本地取出。
    destination.RemoveItem(item);
    box.Items.Add(item);
    item.ParentInventory = box;
    box.RemoveItem(item);

    Assert.Equal(9, storage.currentItemCount);
}

static void ClientTakeMarkerIsConsumedWhenUnloading()
{
    SetupClient();
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    var item = inventory.Items[0];

    // 丢弃补丁已经写入本地取出标记，但潜艇卸载时补丁提前返回、不做预测。
    storage.OnItemTaken(item);
    Submarine.Unloading = true;
    InventoryPatches.RemoveItemPatch.Prefix(inventory, out var unloadingState, item);
    Submarine.Unloading = false;
    Assert.True(unloadingState is null);

    // 标记不能滞留，否则服务端之后移除同一物品会被误判成本地取出。
    InventoryPatches.RemoveItemPatch.Prefix(inventory, out var serverState, item);
    Assert.True(serverState is null);
    Assert.Equal(10, storage.currentItemCount);
}

static void ClientSuppressesBoxInventoryClaim()
{
    SetupClient();
    var storage = CreateStorage();
    var box = storage.itemInventory!;

    box.CreateNetworkEvent();

    Assert.Equal(0, box.NetworkEventCount);

    // 没有存储组件的库存照常发送声明
    var plain = new Inventory();
    plain.CreateNetworkEvent();
    Assert.Equal(1, plain.NetworkEventCount);
}

static void ServerStillSendsBoxInventoryState()
{
    SetupServer();
    var storage = CreateStorage();
    var box = storage.itemInventory!;

    box.CreateNetworkEvent();

    Assert.Equal(1, box.NetworkEventCount);
}

static void ClientIgnoresServerDrivenPut()
{
    SetupClient();
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    var item = CreateItem(storage, 20);
    inventory.Items.Add(item);
    item.ParentInventory = inventory;

    storage.OnPutItemDone(item, trackForNetwork: false);

    Assert.Equal(10, storage.currentItemCount);
    Assert.Equal(8, inventory.Items.Count);
}

static void ClientCompressesLocalPut()
{
    SetupClient();
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    var item = CreateItem(storage, 20);
    inventory.Items.Add(item);
    item.ParentInventory = inventory;

    storage.OnPutItemDone(item, trackForNetwork: true);

    Assert.Equal(11, storage.currentItemCount);
    Assert.Equal(7, inventory.Items.Count);
}

#endregion

#region 客户端数量文字缓存

static void CountTextReusesMeasurementWhileUnchanged()
{
    var storage = CreateStorage();
    var font = new ScalableFont();
    storage.currentItemCount = 25;

    for (int i = 0; i < 5; i++)
    {
        string text = storage.GetCountText(font, out var size);
        Assert.Equal("25/1024", text);
        Assert.Equal(50.0f, size.X);
        Assert.Equal(20.0f, size.Y);
    }

    Assert.Equal(1, font.MeasureCount);
}

static void CountTextRemeasuresWhenCountChanges()
{
    var storage = CreateStorage();
    var font = new ScalableFont();

    storage.currentItemCount = 25;
    storage.GetCountText(font, out _);
    storage.currentItemCount = 26;
    string text = storage.GetCountText(font, out _);

    Assert.Equal("26/1024", text);
    Assert.Equal(2, font.MeasureCount);
}

static void CountTextRemeasuresWhenMaxCountChanges()
{
    var storage = CreateStorage();
    var font = new ScalableFont();
    storage.currentItemCount = 25;

    storage.GetCountText(font, out _);
    typeof(ConditionStorage).GetProperty("maxItemCount")!.SetValue(storage, 2048);
    string text = storage.GetCountText(font, out _);

    Assert.Equal("25/2048", text);
    Assert.Equal(2, font.MeasureCount);
}

static void CountTextRemeasuresWhenFontChanges()
{
    var storage = CreateStorage();
    var font = new ScalableFont();
    storage.currentItemCount = 25;

    storage.GetCountText(font, out _);
    var otherFont = new ScalableFont();
    storage.GetCountText(otherFont, out _);

    Assert.Equal(1, font.MeasureCount);
    Assert.Equal(1, otherFont.MeasureCount);
}

#endregion

#region 查询与事件边界

static void MissingContainerLookupIsCached()
{
    var storage = CreateStorage();
    storage.Item.ContainerComponent = null;

    Assert.Null(storage.itemContainer);
    Assert.Null(storage.itemContainer);
    Assert.Equal(1, storage.Item.ContainerLookupCount);
}

static void CountEventClampsInvalidSavedValues()
{
    Assert.Equal(0, ConditionStorageState.ClampCount(-1, 1024));
    Assert.Equal(1024, ConditionStorageState.ClampCount(1025, 1024));
    Assert.Equal(0, ConditionStorageState.ClampCount(10, -1));
    Assert.Equal(0, ConditionStorageState.ClampCount(10, 0));
}

static void StoreBatchProcessesDuplicateIdsOnce()
{
    CreateServerContext(out var storage, out _, out var target, out var item, out var client);
    var ids = new[] { item.ID, item.ID, item.ID };

    ConditionStorageNetworkServer.HandleStoreBatch(new BatchRequest(1, 1, ids), client);

    Assert.True(target.Items.Contains(item));
    Assert.Equal(0, storage.currentItemCount);
    Assert.Equal(1, target.NetworkEventCount);
}

static void TakeBatchProcessesDuplicateIdsOnce()
{
    CreateServerContext(out var storage, out _, out var target, out var item, out var client);
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    target.Items[0] = item;
    item.ParentInventory = target;
    int spawnsBefore = Entity.Spawner.SpawnQueueCount;
    var ids = new[] { item.ID, item.ID, item.ID };

    ConditionStorageNetworkServer.HandleTakeBatch(new BatchRequest(1, 1, ids), client);

    Assert.Equal(9, storage.currentItemCount);
    Assert.False(target.Items.Contains(item));
    Assert.Equal(spawnsBefore + 1, Entity.Spawner.SpawnQueueCount);
}

static void StoreAndTakeOperationIdsRemainIndependent()
{
    CreateServerContext(out var storage, out _, out var target, out var item, out var client);
    ConditionStorageNetworkServer.HandleTakeBatch(
        new BatchRequest(1, 1, new[] { item.ID }), client);

    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, new[] { item.ID }), client);

    Assert.True(target.Items.Contains(item));
    Assert.Equal(0, storage.currentItemCount);
}

#endregion

#region 服务端库存声明

static SlotInventory CreateClaimInventory(ConditionStorage storage, params Item[][] slots)
    => new() { Slots = slots, Owner = storage.Item };

static void ClaimMatchingStateIsDropped()
{
    SetupServer();
    var storage = CreateStorage();
    var item = CreateItem(storage, 2);
    var inventory = CreateClaimInventory(storage, new[] { item });
    var client = new Client();

    bool run = InventoryClaimPatches.ServerEventReadPatch.Prefix(
        inventory, new ClaimChunk(0, 1, new[] { item.ID }), client);

    // 原版方法被跳过，声明与权威状态一致时不回发任何事件
    Assert.False(run);
    Assert.Equal(0, storage.SyncEventCount);
    Assert.Equal(0, inventory.NetworkEventCount);
}

static void ClaimMismatchIsCorrectedOnce()
{
    SetupServer();
    var storage = CreateStorage();
    var item = CreateItem(storage, 2);
    var inventory = CreateClaimInventory(storage, new[] { item });
    var client = new Client();

    // 失步的客户端把槽位里的代表物品声明成"已取走"
    bool run = InventoryClaimPatches.ServerEventReadPatch.Prefix(
        inventory, new ClaimChunk(0, 1, Array.Empty<ushort>()), client);

    Assert.False(run);
    Assert.Equal(1, storage.SyncEventCount);
    Assert.Equal(1, inventory.NetworkEventCount);
}

static void ChunkedClaimWaitsForEverySlot()
{
    SetupServer();
    var storage = CreateStorage();
    var first = CreateItem(storage, 2);
    var second = CreateItem(storage, 3);
    var third = CreateItem(storage, 4);
    var inventory = CreateClaimInventory(storage, new[] { first }, new[] { second }, new[] { third });
    var client = new Client();

    // 首片只覆盖前两个槽位，第三个槽位还没收到，此时不能拿来比较
    bool run = InventoryClaimPatches.ServerEventReadPatch.Prefix(
        inventory, new ClaimChunk(0, 2, new[] { first.ID }, new[] { second.ID }), client);
    Assert.False(run);
    Assert.Equal(0, storage.SyncEventCount);
    Assert.Equal(0, inventory.NetworkEventCount);

    // 末片到齐后整体与权威状态一致，仍然不需要校正
    run = InventoryClaimPatches.ServerEventReadPatch.Prefix(
        inventory, new ClaimChunk(2, 3, new[] { third.ID }), client);
    Assert.False(run);
    Assert.Equal(0, storage.SyncEventCount);
    Assert.Equal(0, inventory.NetworkEventCount);
}

static void ChunkedClaimCorrectsOnceOnLastChunk()
{
    SetupServer();
    var storage = CreateStorage();
    var first = CreateItem(storage, 2);
    var second = CreateItem(storage, 3);
    var third = CreateItem(storage, 4);
    var inventory = CreateClaimInventory(storage, new[] { first }, new[] { second }, new[] { third });
    var client = new Client();

    InventoryClaimPatches.ServerEventReadPatch.Prefix(
        inventory, new ClaimChunk(0, 2, new[] { first.ID }, new[] { second.ID }), client);
    Assert.Equal(0, storage.SyncEventCount);

    // 末片把第三个槽位声明成空，与权威状态不符；整条声明只校正一次
    bool run = InventoryClaimPatches.ServerEventReadPatch.Prefix(
        inventory, new ClaimChunk(2, 3, Array.Empty<ushort>()), client);

    Assert.False(run);
    Assert.Equal(1, storage.SyncEventCount);
    Assert.Equal(1, inventory.NetworkEventCount);
}

static void ClaimBufferIsReleasedAfterComplete()
{
    SetupServer();
    var storage = CreateStorage();
    var first = CreateItem(storage, 2);
    var second = CreateItem(storage, 3);
    var inventory = CreateClaimInventory(storage, new[] { first }, new[] { second });
    var client = new Client();

    InventoryClaimPatches.ServerEventReadPatch.Prefix(
        inventory, new ClaimChunk(0, 2, new[] { first.ID }, new[] { second.ID }), client);

    // 完整声明之后单独到达的后续分片：缓冲已经释放，它凑不齐所有槽位，
    // 不会被拿来和权威状态比较
    bool run = InventoryClaimPatches.ServerEventReadPatch.Prefix(
        inventory, new ClaimChunk(1, 2, Array.Empty<ushort>()), client);

    Assert.False(run);
    Assert.Equal(0, storage.SyncEventCount);
    Assert.Equal(0, inventory.NetworkEventCount);
}

static void ClaimBufferArrayReuseDoesNotAllocate()
{
    SetupServer();
    var storage = CreateStorage();
    var client = new Client();
    List<ushort>[] buffer = storage.GetClaimBuffer(client, 2);
    buffer[0] = new List<ushort> { 2 };
    storage.ReleaseClaimBuffer(client);

    long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
    List<ushort>[] reused = storage.GetClaimBuffer(client, 2);
    long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

    Assert.Equal(0L, allocated);
    Assert.Null(reused[0]);
    Assert.Null(reused[1]);
}

static void ClaimBufferIsRecreatedWhenCapacityChanges()
{
    SetupServer();
    var storage = CreateStorage();
    var client = new Client();
    List<ushort>[] original = storage.GetClaimBuffer(client, 2);
    original[0] = new List<ushort> { 2 };

    List<ushort>[] resized = storage.GetClaimBuffer(client, 3);

    Assert.False(ReferenceEquals(original, resized));
    Assert.Equal(3, resized.Length);
    Assert.Null(resized[0]);
    Assert.Null(resized[1]);
    Assert.Null(resized[2]);
}

static void ClaimWithoutStorageReachesVanilla()
{
    SetupServer();
    var inventory = new SlotInventory();

    // 没有存储组件的库存照常走原版处理
    bool run = InventoryClaimPatches.ServerEventReadPatch.Prefix(
        inventory, new ClaimChunk(0, 0), new Client());

    Assert.True(run);
}

#endregion

#region 新箱子、原版先到的物品与满箱

static (ConditionStorage Storage, Inventory Source, ItemInventory Target, Client Client) CreateFreshBoxContext()
{
    CreateServerContext(out var storage, out var source, out var target, out _, out var client);
    // 从未装过物品的箱子：没有物品类型，也没有代表物品
    storage.itemType = null;
    source.Items.Clear();
    Plugin.DebugConsole.Warnings.Clear();
    return (storage, source, target, client);
}

static Item AddSourceItem(ConditionStorage storage, Inventory source, Client client, ushort id, ItemPrefab prefab)
{
    var item = CreateItem(storage, id, prefab);
    source.Items.Add(item);
    item.ParentInventory = source;
    client.Character!.InteractableItems.Add(item);
    return item;
}

static void FreshBoxAcceptsFirstStore()
{
    var (storage, source, target, client) = CreateFreshBoxContext();
    var bolts = new ItemPrefab("bolts");
    var first = AddSourceItem(storage, source, client, 2, bolts);

    ConditionStorageNetworkServer.HandleStoreBatch(new BatchRequest(1, 1, new[] { first.ID }), client);

    Assert.True(target.Items.Contains(first));
    Assert.Equal("bolts", storage.itemType!.Identifier);
    Assert.Equal(0, Plugin.DebugConsole.Warnings.Count);

    // 类型定下来之后只接受同一种物品
    var fuel = AddSourceItem(storage, source, client, 3, new ItemPrefab("fuel"));
    ConditionStorageNetworkServer.HandleStoreBatch(new BatchRequest(2, 1, new[] { fuel.ID }), client);

    Assert.False(target.Items.Contains(fuel));
    Assert.True(source.Items.Contains(fuel));
    Assert.True(Assert.Single(Plugin.DebugConsole.Warnings).Contains("TypeMismatchx1"));
}

static void FreshBoxMixedBatch()
{
    var (storage, source, target, client) = CreateFreshBoxContext();
    var bolts = new ItemPrefab("bolts");
    var first = AddSourceItem(storage, source, client, 2, bolts);
    var second = AddSourceItem(storage, source, client, 3, bolts);
    var fuel = AddSourceItem(storage, source, client, 4, new ItemPrefab("fuel"));

    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, new[] { first.ID, second.ID, fuel.ID }), client);

    Assert.True(target.Items.Contains(first));
    Assert.True(target.Items.Contains(second));
    Assert.False(target.Items.Contains(fuel));
    Assert.Equal("bolts", storage.itemType!.Identifier);
    Assert.True(Assert.Single(Plugin.DebugConsole.Warnings).Contains("accepted=2"));
}

static void FreshBoxStoresEight()
{
    var (storage, source, target, client) = CreateFreshBoxContext();
    var bolts = new ItemPrefab("bolts");
    var ids = new List<ushort>();
    for (ushort id = 2; id < 10; id++) { ids.Add(AddSourceItem(storage, source, client, id, bolts).ID); }

    ConditionStorageNetworkServer.HandleStoreBatch(new BatchRequest(1, 1, ids.ToArray()), client);

    Assert.Equal(7, target.Items.Count);
    Assert.Equal(1, storage.currentItemCount);
    Assert.Equal(0, source.Items.Count);
    Assert.Equal(0, Plugin.DebugConsole.Warnings.Count);
}

static void VanillaFirstItemsAreSkipped()
{
    CreateServerContext(out var storage, out var source, out var target, out var item, out var client);
    Plugin.DebugConsole.Warnings.Clear();

    // 原版路径先把物品放进了目标槽位
    source.Items.Remove(item);
    target.Items.Add(item);
    item.ParentInventory = target;
    storage.Update(0.0f, new Camera());
    int syncBefore = storage.SyncEventCount;

    ConditionStorageNetworkServer.HandleStoreBatch(new BatchRequest(1, 1, new[] { item.ID }), client);

    // 数量没有变化，也不是拒绝，所以不该强制重发数量
    Assert.Equal(syncBefore, storage.SyncEventCount);
    Assert.Equal(0, Plugin.DebugConsole.Warnings.Count);
}

static void AbsorbedItemsAreSkipped()
{
    CreateServerContext(out var storage, out _, out var target, out _, out var client);
    Plugin.DebugConsole.Warnings.Clear();
    FillPreservedItems(storage, 10);
    var absorbed = CreateItem(storage, 50);
    Assert.True(target.TryPutItem(absorbed, 0, false, false, client.Character, true));
    Assert.Equal(1, storage.currentItemCount);
    Assert.True(absorbed.IsInRemoveQueue);
    storage.Update(0.0f, new Camera());
    int syncBefore = storage.SyncEventCount;

    // 客户端把自己压缩过的物品也放进了批量消息，而原版路径已经在服务端压缩了它
    ConditionStorageNetworkServer.HandleStoreBatch(new BatchRequest(1, 1, new[] { absorbed.ID }), client);

    Assert.Equal(syncBefore, storage.SyncEventCount);
    Assert.Equal(0, Plugin.DebugConsole.Warnings.Count);
}

static void ForeignAbsorbedItemsAreRejected()
{
    CreateServerContext(out var storage, out _, out var target, out _, out var client);
    Plugin.DebugConsole.Warnings.Clear();
    FillPreservedItems(storage, 10);

    // 另一个箱子压缩了这个物品：它不属于本箱子的批量放入，必须照常拒绝并校正客户端
    var other = CreateStorage(containerId: 2);
    var absorbed = CreateItem(storage, 50);
    ConditionStorageAbsorbedItems.Mark(absorbed, other);
    absorbed.IsInRemoveQueue = true;

    storage.Update(0.0f, new Camera());
    int syncBefore = storage.SyncEventCount;

    ConditionStorageNetworkServer.HandleStoreBatch(new BatchRequest(1, 1, new[] { absorbed.ID }), client);

    Assert.Equal(7, target.Items.Count);
    Assert.Equal(syncBefore + 1, storage.SyncEventCount);
    Assert.True(Assert.Single(Plugin.DebugConsole.Warnings).Contains("ItemQueuedForRemovalx1"));
}

static void ForeignTypeAlreadyInSlotIsRejected()
{
    CreateServerContext(out var storage, out _, out var target, out _, out var client);
    Plugin.DebugConsole.Warnings.Clear();

    // 原版路径把一个类型不符的物品放进了槽位：它不能算作本箱子的批量放入
    var foreign = CreateItem(storage, 2, new ItemPrefab("other"));
    target.Items.Add(foreign);
    foreign.ParentInventory = target;
    storage.Update(0.0f, new Camera());
    int syncBefore = storage.SyncEventCount;

    ConditionStorageNetworkServer.HandleStoreBatch(new BatchRequest(1, 1, new[] { foreign.ID }), client);

    Assert.Equal(syncBefore + 1, storage.SyncEventCount);
    Assert.True(Assert.Single(Plugin.DebugConsole.Warnings).Contains("TypeMismatchx1"));
}

static void FullBoxSkipsVanillaHandledItems()
{
    CreateServerContext(out var storage, out var source, out var target, out var item, out var client);
    Plugin.DebugConsole.Warnings.Clear();
    FillPreservedItems(storage, 10);

    // 原版路径先把物品放进了槽位，随后计数被填满
    source.Items.Remove(item);
    target.Items.Add(item);
    item.ParentInventory = target;
    storage.currentItemCount = 1024;

    // 原版路径同时压缩了另一个物品
    var absorbed = CreateItem(storage, 50);
    ConditionStorageAbsorbedItems.Mark(absorbed, storage);
    absorbed.IsInRemoveQueue = true;

    storage.Update(0.0f, new Camera());
    int syncBefore = storage.SyncEventCount;

    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, new[] { item.ID, absorbed.ID }), client);

    // 计数已满不能掩盖"原版已经处理过"：不告警，也不强制重发数量
    Assert.Equal(syncBefore, storage.SyncEventCount);
    Assert.Equal(0, Plugin.DebugConsole.Warnings.Count);
}

static void LoadingRestoresEveryStoredEntity()
{
    CreateServerContext(out var storage, out _, out var target, out _, out _);
    // 与读档一致：计数先恢复成满的，存档里的实体再逐个放回槽位
    storage.currentItemCount = 1024;

    InventoryPatches.OnMapLoadedPatch.Prefix();
    try
    {
        for (ushort id = 10; id < 18; id++)
        {
            var saved = CreateItem(storage, id);
            Assert.True(target.TryPutItem(saved, 0, false, false, null, false));
        }
    }
    finally
    {
        InventoryPatches.OnMapLoadedPatch.Finalizer(null);
    }

    Assert.Equal(8, target.Items.Count);
    Assert.Equal(1024, storage.currentItemCount);

    // 读档结束之后照常拒绝
    Assert.False(target.CanBePutInSlot(CreateItem(storage, 18), 0));
}

static void FullBoxReportsNoRoomToVanillaQueries()
{
    CreateServerContext(out var storage, out _, out var target, out var item, out _);
    storage.currentItemCount = 1024;
    FillPreservedItems(storage, 10);

    // 原版的原型查询和数量提示都要知道这个槽位已经放不下
    Assert.False(target.CanBePutInSlot(item.Prefab, 0));
    Assert.Equal(0, target.HowManyCanBePut(item.Prefab, 0));

    // 计数腾出一个之后照常报告还能放
    storage.currentItemCount = 1023;
    Assert.True(target.CanBePutInSlot(item.Prefab, 0));
    Assert.Equal(1, target.HowManyCanBePut(item.Prefab, 0));

    // 没有存储组件的物品库存不受影响
    var plain = new ItemInventory { Container = new ItemContainer() };
    Assert.True(plain.CanBePutInSlot(item.Prefab, 0));
    Assert.Equal(8, plain.HowManyCanBePut(item.Prefab, 0));
}

static void FullBoxRefusesVanillaPut()
{
    CreateServerContext(out var storage, out var source, out var target, out var item, out var client);
    storage.currentItemCount = 1024;
    FillPreservedItems(storage, 10);

    Assert.False(target.CanBePutInSlot(item, 0));
    Assert.False(target.TryPutItem(item, 0, false, false, client.Character, true));
    Assert.Equal(7, target.Items.Count);
    Assert.Equal(1024, storage.currentItemCount);

    // 取走一个之后又腾出了计数，可以继续放入
    storage.currentItemCount = 1023;
    Assert.True(target.CanBePutInSlot(item, 0));
}

static void FullBoxPlacesRepresentatives()
{
    CreateServerContext(out var storage, out _, out var target, out _, out var client);
    // 与读档一致：计数已经是满的，代表物品再逐个放回槽位
    storage.currentItemCount = 1024;

    for (ushort id = 10; id < 17; id++)
    {
        var representative = CreateItem(storage, id);
        Assert.True(target.TryPutItem(representative, 0, false, false, client.Character, true));
    }

    Assert.Equal(7, target.Items.Count);
    Assert.Equal(1024, storage.currentItemCount);
    Assert.False(target.CanBePutInSlot(CreateItem(storage, 17), 0));
}

static void BoxBelowLimitAcceptsVanillaPut()
{
    CreateServerContext(out var storage, out _, out var target, out var item, out var client);
    storage.currentItemCount = 1023;
    FillPreservedItems(storage, 10);

    // 第 8 个实体会被压进计数，不算放不下
    Assert.True(target.CanBePutInSlot(item, 0));
    Assert.True(target.TryPutItem(item, 0, false, false, client.Character, true));
    Assert.Equal(1024, storage.currentItemCount);
    Assert.Equal(7, target.Items.Count);

    // 没有存储组件的物品库存不受影响
    var plain = new ItemInventory();
    Assert.True(plain.CanBePutInSlot(CreateItem(storage, 30), 0));
}

#endregion

#region 服务端单物品校验

static void ServerRejectsAttachedPickup()
{
    CreateServerContext(out _, out var source, out var target, out var item, out var client);
    item.PickableComponent = new Barotrauma.Items.Components.Pickable
    {
        IsAttached = true,
        PickingDone = false
    };

    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, new[] { item.ID }), client);

    Assert.False(target.Items.Contains(item));
    Assert.True(source.Items.Contains(item));
}

static void ServerRejectsAttachedHoldable()
{
    CreateServerContext(out _, out var source, out var target, out var item, out var client);
    item.HoldableComponent = new Barotrauma.Items.Components.Holdable { CanBeDeattachedResult = false };

    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, new[] { item.ID }), client);

    Assert.False(target.Items.Contains(item));
    Assert.True(source.Items.Contains(item));
}

static void ServerMovesAuthorizedItem()
{
    CreateServerContext(out var storage, out var source, out var target, out var item, out var client);
    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, new[] { item.ID }), client);

    Assert.True(target.Items.Contains(item));
    Assert.False(source.Items.Contains(item));
    Assert.Equal(1, target.NetworkEventCount);
    Assert.Equal(1, source.NetworkEventCount);
}

static void ServerAcceptsPreviouslyDroppedItem()
{
    CreateServerContext(out _, out var source, out var target, out var item, out var client);
    item.ParentInventory = null;
    item.PreviousParentInventory = source;

    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, new[] { item.ID }), client);

    Assert.True(target.Items.Contains(item));
    Assert.Equal(1, source.NetworkEventCount);
}

static void ServerRejectsRemovedItem()
{
    CreateServerContext(out _, out var source, out var target, out var item, out var client);
    item.Removed = true;

    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, new[] { item.ID }), client);

    Assert.False(target.Items.Contains(item));
    Assert.True(source.Items.Contains(item));
}

static void ServerRejectsQueuedItem()
{
    CreateServerContext(out _, out var source, out var target, out var item, out var client);
    item.IsInRemoveQueue = true;

    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, new[] { item.ID }), client);

    Assert.False(target.Items.Contains(item));
    Assert.True(source.Items.Contains(item));
}

static void ServerRejectsDifferentPrefab()
{
    CreateServerContext(out var storage, out var source, out var target, out _, out var client);
    var item = CreateItem(storage, 2, new ItemPrefab("other"));
    source.Items.Add(item);
    item.ParentInventory = source;

    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, new[] { item.ID }), client);

    Assert.False(target.Items.Contains(item));
    Assert.True(source.Items.Contains(item));
}

static void ServerRejectsTargetAccess()
{
    CreateServerContext(out _, out var source, out var target, out var item, out var client);
    client.Character!.AccessibleInventories.Remove(target);

    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, new[] { item.ID }), client);

    Assert.False(target.Items.Contains(item));
    Assert.True(source.Items.Contains(item));
}

static void ServerRejectsInteractAccess()
{
    CreateServerContext(out _, out var source, out var target, out var item, out var client);
    client.Character!.InteractableItems.Clear();

    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, new[] { item.ID }), client);

    Assert.False(target.Items.Contains(item));
    Assert.True(source.Items.Contains(item));
}

static void ServerRejectsFullStack()
{
    CreateServerContext(out var storage, out var source, out var target, out var item, out var client);
    storage.currentItemCount = 1024;

    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, new[] { item.ID }), client);

    Assert.False(target.Items.Contains(item));
    Assert.True(source.Items.Contains(item));
}

static void ServerRejectsTargetSlot()
{
    CreateServerContext(out _, out var source, out var target, out var item, out var client);
    target.RejectPut = true;

    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, new[] { item.ID }), client);

    Assert.False(target.Items.Contains(item));
    Assert.True(source.Items.Contains(item));
    Assert.True(ReferenceEquals(source, item.ParentInventory));
}

static void ServerSyncsSourceInventoryOnRejection()
{
    CreateServerContext(out _, out var source, out var target, out var item, out var client);
    client.Character!.InteractableItems.Clear();

    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, new[] { item.ID }), client);

    // 物品被拒绝后仍然留在来源库存里，客户端已经把它移走了，必须回发来源库存的权威状态
    Assert.True(source.Items.Contains(item));
    Assert.False(target.Items.Contains(item));
    Assert.Equal(1, source.NetworkEventCount);
}

#endregion

#region 入箱工具

static void PushCollectsOnlyFilledBoxes()
{
    SetupServer();
    var emptyBox = CreateStorage(containerId: 1);
    var filledBox = CreateStorage(containerId: 2);
    FillPreservedItems(filledBox, 10);

    var container = new Inventory();
    container.Items.Add(emptyBox.Item);
    container.Items.Add(filledBox.Item);

    List<ConditionStorage> boxes = ConditionStoragePush.CollectBoxes(container);

    Assert.Equal(1, boxes.Count);
    Assert.True(ReferenceEquals(boxes[0], filledBox));
}

static void PushCollectsEmptyBoxesLast()
{
    SetupServer();
    var emptyBox = CreateStorage(containerId: 1);
    var filledBox = CreateStorage(containerId: 2);
    FillPreservedItems(filledBox, 10);

    var container = new Inventory();
    container.Items.Add(emptyBox.Item);
    container.Items.Add(filledBox.Item);

    List<ConditionStorage> boxes = ConditionStoragePush.CollectBoxes(container, includeEmpty: true);

    Assert.Equal(2, boxes.Count);
    Assert.True(ReferenceEquals(boxes[0], filledBox));
    Assert.True(ReferenceEquals(boxes[1], emptyBox));
}

static void OutputCollectionDescendsIntoContainers()
{
    SetupServer();
    var product = new Item { ID = 10, Prefab = new ItemPrefab("test-item") };
    Entity.Register(product);
    var crateInventory = new ItemInventory();
    var crate = new Item { ID = 11, Prefab = new ItemPrefab("metal-box"), OwnInventory = crateInventory };
    Entity.Register(crate);
    crateInventory.Owner = crate;
    crateInventory.Items.Add(product);
    product.ParentInventory = crateInventory;

    var storage = CreateStorage(containerId: 12);
    FillPreservedItems(storage, 20);

    var output = new Inventory();
    output.Items.Add(crate);
    crate.ParentInventory = output;
    output.Items.Add(storage.Item);
    storage.Item.ParentInventory = output;

    List<Item> items = ConditionStoragePush.CollectOutputItems(output);

    // 容器内的产物排在容器前面，存储箱自己的代表物品不展开
    Assert.Equal(3, items.Count);
    Assert.True(ReferenceEquals(items[0], product));
    Assert.True(ReferenceEquals(items[1], crate));
    Assert.True(ReferenceEquals(items[2], storage.Item));
}

static void PushKeepsItemWhenBoxRefuses()
{
    SetupServer();
    var box = CreateStorage();
    FillPreservedItems(box, 10);
    box.itemInventory!.RejectPut = true;

    var source = new Inventory();
    var item = CreateItem(box, 50);
    source.Items.Add(item);
    item.ParentInventory = source;

    bool pushed = ConditionStoragePush.TryPushIntoAny(item, [box], user: null);

    Assert.False(pushed);
    Assert.True(source.Items.Contains(item));
    Assert.Equal(7, box.itemInventory.Items.Count);
}

static void PushSkipsBoxItems()
{
    SetupServer();
    var box = CreateStorage();
    FillPreservedItems(box, 10);

    var source = new Inventory();
    source.Items.Add(box.Item);
    box.Item.ParentInventory = source;

    bool pushed = ConditionStoragePush.TryPushIntoAny(box.Item, [box], user: null);

    Assert.False(pushed);
    Assert.True(source.Items.Contains(box.Item));
}

static void PushRegistersLocalTakeWhenUserIsPassed()
{
    SetupClient();
    var source = CreateStorage(containerId: 1);
    source.currentItemCount = 10;
    FillPreservedItems(source, 10);
    var target = CreateStorage(containerId: 2);
    FillPreservedItems(target, 20);

    var character = new Character();
    Character.Controlled = character;
    var item = source.itemInventory!.Items[0];

    Assert.True(ConditionStoragePush.TryPushIntoAny(item, [target], character));

    // 带使用者时丢弃补丁才登记本地取出，客户端随之做预测
    Assert.Equal(9, source.currentItemCount);
    Assert.False(source.itemInventory.Items.Contains(item));
}

static void PushWithoutUserDoesNotRegisterLocalTake()
{
    SetupClient();
    var source = CreateStorage(containerId: 1);
    source.currentItemCount = 10;
    FillPreservedItems(source, 10);
    var target = CreateStorage(containerId: 2);
    FillPreservedItems(target, 20);

    var item = source.itemInventory!.Items[0];

    Assert.True(ConditionStoragePush.TryPushIntoAny(item, [target], user: null));

    // 没有使用者就没有本地取出标记，客户端不做预测，数量留给服务端校正
    Assert.Equal(10, source.currentItemCount);
}

static void TransferQueuesRequestWithoutMovingItems()
{
    var network = SetupClient();
    var box = CreateStorage();
    FillPreservedItems(box, 10);

    var source = new Inventory();
    var item = CreateItem(box, 50);
    source.Items.Add(item);
    item.ParentInventory = source;

    Assert.True(ConditionStoragePush.TryTransferIntoAny(item, [box], user: null));

    // 客户端不做本地移动：物品仍在来源库存里，箱子也没有收到它
    Assert.True(source.Items.Contains(item));
    Assert.False(box.itemInventory!.Items.Contains(item));
    Assert.Equal(0, box.currentItemCount);

    // 只排队不放入时组件不会自己更新，必须显式发送
    box.FlushRequests();

    var request = Assert.Single(network.Sent);
    var data = Assert.IsType<BatchRequest>(request.Data);
    Assert.Equal(1, data.ItemIds.Length);
    Assert.Equal((ushort)50, data.ItemIds[0]);
}

static void TransferMovesItemsDirectly()
{
    SetupServer();
    var box = CreateStorage();
    FillPreservedItems(box, 10);

    var source = new Inventory();
    var item = CreateItem(box, 50);
    source.Items.Add(item);
    item.ParentInventory = source;

    Assert.True(ConditionStoragePush.TryTransferIntoAny(item, [box], user: null));

    // 服务端和单机直接移动：物品进入箱子并被压进计数
    Assert.False(source.Items.Contains(item));
    Assert.Equal(1, box.currentItemCount);
}

static void TransferSkipsBoxesThatCannotHoldTheItem()
{
    var network = SetupClient();
    var otherBox = CreateStorage(containerId: 1);
    otherBox.itemType = new ItemPrefab("other");
    FillPreservedItems(otherBox, 10);
    var box = CreateStorage(containerId: 2);
    FillPreservedItems(box, 20);

    var source = new Inventory();
    var item = CreateItem(box, 50);
    source.Items.Add(item);
    item.ParentInventory = source;

    Assert.True(ConditionStoragePush.TryTransferIntoAny(item, [otherBox, box], user: null));

    otherBox.FlushRequests();
    box.FlushRequests();

    // 类型不符的箱子不接收，物品只排进能收下它的那个箱子
    var request = Assert.Single(network.Sent);
    var data = Assert.IsType<BatchRequest>(request.Data);
    Assert.Equal((ushort)2, data.ContainerId);
}

#endregion

#region 修复回归与补丁路径

static void BoxTransferSendsOnlyTargetBatch()
{
    var network = SetupClient();
    var source = CreateStorage(containerId: 1);
    source.currentItemCount = 10;
    FillPreservedItems(source, 10);
    var target = CreateStorage(containerId: 2);
    FillPreservedItems(target, 20);
    var character = new Character();
    Character.Controlled = character;
    var item = source.itemInventory!.Items[0];

    try
    {
        Assert.True(target.itemInventory!.TryPutItem(item, 0, false, false, character, true));

        // 来源箱保留本地预测，但不发送取出请求
        Assert.Equal(9, source.currentItemCount);
        Assert.False(source.itemInventory.Items.Contains(item));

        source.FlushRequests();
        target.FlushRequests();

        var request = Assert.Single(network.Sent);
        Assert.Equal("StoreBatch", request.Header.ToString());
        var data = Assert.IsType<BatchRequest>(request.Data);
        Assert.Equal((ushort)2, data.ContainerId);
        Assert.Equal(item.ID, data.ItemIds[0]);
    }
    finally
    {
        Character.Controlled = null;
    }
}

static void RejectedCrossBoxStoreSyncsSourceCount()
{
    SetupServer();
    var sourceBox = CreateStorage(containerId: 1);
    sourceBox.currentItemCount = 10;
    FillPreservedItems(sourceBox, 10);
    var targetBox = CreateStorage(containerId: 2);
    targetBox.itemType = new ItemPrefab("other");
    FillPreservedItems(targetBox, 20);
    var item = sourceBox.itemInventory!.Items[0];

    var character = new Character();
    character.AccessibleInventories.Add(sourceBox.itemInventory);
    character.AccessibleInventories.Add(targetBox.itemInventory!);
    character.InteractableItems.Add(item);
    var client = new Client { Character = character };
    int syncBefore = sourceBox.SyncEventCount;

    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 2, new[] { item.ID }), client);

    // 目标类型不符被拒绝：物品留在来源箱，来源箱强制回发权威数量
    Assert.True(sourceBox.itemInventory.Items.Contains(item));
    Assert.True(ReferenceEquals(item.ParentInventory, sourceBox.itemInventory));
    Assert.Equal(syncBefore + 1, sourceBox.SyncEventCount);
}

static void UpdateDefersDeactivationUntilPostUpdate()
{
    SetupServer();
    var storage = CreateStorage();
    storage.currentItemCount = 10;

    storage.Update(0.0f, new Camera());
    // 更新期间先不直接停用，避免 Item.Update 遍历组件时移除自己
    Assert.True(storage.IsActive);

    ConditionStorage.FlushPendingDeactivations(0.0f);
    Assert.False(storage.IsActive);

    // 停用前又有新工作，取消排队的停用
    storage.currentItemCount = 11;
    storage.Update(0.0f, new Camera());
    storage.currentItemCount = 12;
    ConditionStorage.FlushPendingDeactivations(0.0f);
    Assert.True(storage.IsActive);
}

static void AbsorbedAutoPutIsRejected()
{
    SetupServer();
    var storage = CreateStorage();
    var absorbed = CreateItem(storage, 2);
    ConditionStorageAbsorbedItems.Mark(absorbed, storage);

    bool result = true;
    Assert.False(InventoryPatches.TryPutItemAutoPatch.Prefix(absorbed, ref result));
    Assert.False(result);

    var normal = CreateItem(storage, 3);
    result = false;
    Assert.True(InventoryPatches.TryPutItemAutoPatch.Prefix(normal, ref result));
}

static void ClientEventReadAppliesStateAndIgnoresStale()
{
    SetupClient();
    var storage = CreateStorage();
    var message = new EventMessage()
        .AddRanged(5)
        .AddIdentifier((Identifier)"bolts")
        .AddRanged(2)
        .AddSingle(75.0f);

    storage.ClientEventRead(message, 10.0f);

    Assert.Equal(5, storage.currentItemCount);
    Assert.Equal("bolts", storage.ItemIdentifier.Value);
    Assert.Equal(2, storage.QualityStacked);
    Assert.Equal(75.0f, storage.ConditionStacked);

    var stale = new EventMessage()
        .AddRanged(9)
        .AddIdentifier((Identifier)"fuel")
        .AddRanged(1)
        .AddSingle(1.0f);

    storage.ClientEventRead(stale, 5.0f);

    Assert.Equal(5, storage.currentItemCount);
    Assert.Equal("bolts", storage.ItemIdentifier.Value);
    Assert.Equal(2, storage.QualityStacked);
    Assert.Equal(75.0f, storage.ConditionStacked);

    // 服务端清空元数据后，客户端同样解除物品类型锁定
    var cleared = new EventMessage()
        .AddRanged(0)
        .AddIdentifier(Identifier.Empty)
        .AddRanged(0)
        .AddSingle(float.NaN);
    storage.ClientEventRead(cleared, 20.0f);
    Assert.Equal(0, storage.currentItemCount);
    Assert.Null(storage.itemType);
}

static void ServerEventWriteClampsCountAndQuality()
{
    SetupServer();
    var storage = CreateStorage();

    // 事件数据在状态变化前创建，写出时必须读取当前值而不是创建时的快照
    ItemComponent.IEventData data = storage.ServerGetEventData();
    Assert.True(storage.ValidateEventData(data!));

    storage.currentItemCount = 2000;
    storage.QualityStacked = 150;
    storage.ConditionStacked = 42.0f;
    storage.ItemIdentifier = "updated";

    var writer = new EventWriter();
    storage.ServerEventWrite(writer, new Client(), data);

    Assert.Equal(2, writer.RangedValues.Count);
    Assert.Equal((1024, 0, 1024), writer.RangedValues[0]);
    Assert.Equal((100, 0, 100), writer.RangedValues[1]);
    Assert.Equal("updated", writer.Identifier.Value);
    Assert.Equal(42.0f, writer.Single);
}

static void DeconstructorPrefixPushesIntoLinkedBox()
{
    SetupServer();
    var box = CreateStorage(containerId: 1);
    var representative = CreateItem(box, 2);
    box.itemInventory!.Items.Add(representative);
    representative.ParentInventory = box.itemInventory;

    var linkedInventory = new ItemInventory();
    var linkedContainer = new ItemContainer { Inventory = linkedInventory };
    var linkedItem = new Item
    {
        ID = 3,
        Prefab = new ItemPrefab("locker"),
        OwnInventory = linkedInventory,
        ContainerComponent = linkedContainer
    };
    linkedInventory.Owner = linkedItem;
    linkedInventory.Items.Add(box.Item);
    box.Item.ParentInventory = linkedInventory;

    var outputInventory = new ItemInventory();
    var outputContainer = new ItemContainer { Inventory = outputInventory };
    var product = new Item { ID = 4, Prefab = box.itemType! };
    Entity.Register(product);
    outputInventory.Items.Add(product);
    product.ParentInventory = outputInventory;

    var deconstructorItem = new Item { ID = 5, Prefab = new ItemPrefab("deconstructor") };
    Entity.Register(deconstructorItem);
    var deconstructor = new Deconstructor(deconstructorItem) { OutputContainer = outputContainer };
    deconstructorItem.linkedTo.Add(linkedItem);

    DeconstructorPatches.PutItemsToLinkedContainerPatch.Prefix(deconstructor);

    Assert.False(outputInventory.Items.Contains(product));
    Assert.True(box.itemInventory.Items.Contains(product));
}

static void FabricatorOverlayHighlightsBox()
{
    SetupClient();
    var box = CreateStorage(containerId: 1);
    var stacked = CreateItem(box, 2);
    box.itemInventory!.Items.Add(stacked);
    stacked.ParentInventory = box.itemInventory;

    var linkedInventory = new Inventory { visualSlots = new[] { new VisualSlot() } };
    linkedInventory.Items.Add(box.Item);
    box.Item.ParentInventory = linkedInventory;

    var fabricator = new Fabricator();
    fabricator.TestHighlightTimer = 0.0f;
    var required = new FabricationRecipe.RequiredItem
    {
        Predicate = item => item.Prefab.Identifier == "test-item"
    };
    fabricator.TestMissingCounts[required] = 1;
    fabricator.TestLinkedInventories.Add(linkedInventory);

    FabricatorPatches.DrawInputOverLayPatch.Prefix(fabricator, out bool state);
    Assert.True(state);
    FabricatorPatches.DrawInputOverLayPatch.Postfix(fabricator, state);

    Assert.True(linkedInventory.visualSlots![0].Highlighted);
}

static void MergeStacksPrefixPushesIntoBox()
{
    SetupServer();
    var box = CreateStorage(containerId: 1);
    var representative = CreateItem(box, 2);
    box.itemInventory!.Items.Add(representative);
    representative.ParentInventory = box.itemInventory;

    var containerInventory = new ItemInventory();
    var loose = CreateItem(box, 3);
    containerInventory.Items.Add(loose);
    loose.ParentInventory = containerInventory;
    containerInventory.Items.Add(box.Item);
    box.Item.ParentInventory = containerInventory;

    var itemContainer = new ItemContainer { Inventory = containerInventory };
    ItemContainerPatches.MergeStacksPatch.Prefix(itemContainer);

    Assert.False(containerInventory.Items.Contains(loose));
    Assert.True(box.itemInventory.Items.Contains(loose));
}

static void MergeStacksPrefixIgnoresEmptyBoxes()
{
    SetupServer();
    var box = CreateStorage(containerId: 1);

    var containerInventory = new ItemInventory();
    var loose = CreateItem(box, 3);
    containerInventory.Items.Add(loose);
    loose.ParentInventory = containerInventory;
    containerInventory.Items.Add(box.Item);
    box.Item.ParentInventory = containerInventory;

    var itemContainer = new ItemContainer { Inventory = containerInventory };
    ItemContainerPatches.MergeStacksPatch.Prefix(itemContainer);

    Assert.True(containerInventory.Items.Contains(loose));
    Assert.False(box.itemInventory!.Items.Contains(loose));
}

static void SlotTooltipIncludesStoredCount()
{
    SetupServer();
    var storage = CreateStorage();
    storage.currentItemCount = 12;

    LocalizedString tooltip = new();
    InventorySlotHooks.OnItemSlotGetTooltip(ref tooltip, storage.Item, storage.itemInventory!.Items, new Character());

    Assert.True(tooltip.Value.Contains("12/1024"));
}

#endregion

#region 测试辅助

static void EmptyBoxClearsLockedItemType()
{
    var (storage, source, target, client) = CreateFreshBoxContext();
    var first = AddSourceItem(storage, source, client, 2, new ItemPrefab("bolts"));

    ConditionStorageNetworkServer.HandleStoreBatch(new BatchRequest(1, 1, new[] { first.ID }), client);
    Assert.Equal("bolts", storage.itemType!.Identifier);
    Assert.Equal(0, storage.currentItemCount);
    storage.Update(0.0f, new Camera());
    Assert.Equal(1, storage.SyncEventCount);

    // 取空箱子：槽位和计数都为空，应清掉旧物品类型并补发一次状态事件
    target.RemoveItem(first);
    Assert.True(storage.IsStackEmpty);
    Assert.Null(storage.itemType);
    storage.Update(0.0f, new Camera());
    Assert.Equal(2, storage.SyncEventCount);

    var fuel = AddSourceItem(storage, source, client, 3, new ItemPrefab("fuel"));
    ConditionStorageNetworkServer.HandleStoreBatch(new BatchRequest(2, 1, new[] { fuel.ID }), client);

    Assert.True(target.Items.Contains(fuel));
    Assert.Equal("fuel", storage.itemType!.Identifier);
    Assert.Equal(0, Plugin.DebugConsole.Warnings.Count);
}

static void EmptyBoxIgnoresStaleSavedItemType()
{
    var (storage, source, target, client) = CreateFreshBoxContext();
    storage.itemType = new ItemPrefab("bolts");
    var fuel = AddSourceItem(storage, source, client, 2, new ItemPrefab("fuel"));

    ConditionStorageNetworkServer.HandleStoreBatch(new BatchRequest(1, 1, new[] { fuel.ID }), client);

    Assert.True(target.Items.Contains(fuel));
    Assert.Equal("fuel", storage.itemType!.Identifier);
    Assert.Equal(0, Plugin.DebugConsole.Warnings.Count);
}

static void SkippedStoreDoesNotSendTargetInventoryEvent()
{
    CreateServerContext(out var storage, out var source, out var target, out var item, out var client);
    Plugin.DebugConsole.Warnings.Clear();

    // 原版路径先把物品放进了槽位，随后计数被填满
    source.Items.Remove(item);
    target.Items.Add(item);
    item.ParentInventory = target;
    storage.currentItemCount = 1024;

    // 原版路径同时压缩了另一个物品
    var absorbed = CreateItem(storage, 50);
    ConditionStorageAbsorbedItems.Mark(absorbed, storage);
    absorbed.IsInRemoveQueue = true;

    storage.Update(0.0f, new Camera());
    int syncBefore = storage.SyncEventCount;

    ConditionStorageNetworkServer.HandleStoreBatch(
        new BatchRequest(1, 1, new[] { item.ID, absorbed.ID }), client);

    // 全部被原版路径处理过：不告警、不重发数量，也不额外发送目标库存事件
    Assert.Equal(syncBefore, storage.SyncEventCount);
    Assert.Equal(0, target.NetworkEventCount);
    Assert.Equal(0, Plugin.DebugConsole.Warnings.Count);
}

static void ClientClearsMetadataWhenBoxEmptied()
{
    SetupClient();
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;
    var item = CreateItem(storage, 2);
    inventory.Items.Add(item);
    item.ParentInventory = inventory;
    storage.itemType = item.Prefab;

    storage.OnItemTaken(item);
    inventory.RemoveItem(item);

    Assert.True(storage.IsStackEmpty);
    Assert.Null(storage.itemType);
    Assert.Equal(0, storage.currentItemCount);
}

static void CountEventsShareDedupKey()
{
    SetupServer();
    var storage = CreateStorage();
    storage.currentItemCount = 1;
    var first = storage.ServerGetEventData();
    storage.currentItemCount = 1024;
    var second = storage.ServerGetEventData();

    Assert.True(first.Equals(second));
    Assert.True(storage.ValidateEventData(first));
}

static void SlotRejectsMismatchedConditionLikeVanilla()
{
    SetupServer();
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;
    var first = CreateItem(storage, 2);
    first.Condition = 100.0f;
    inventory.Items.Add(first);
    first.ParentInventory = inventory;

    var damaged = CreateItem(storage, 3);
    damaged.Condition = 50.0f;
    Assert.False(inventory.CanBePutInSlot(damaged, 0));

    var worn = CreateItem(storage, 4);
    worn.Condition = 0.0f;
    Assert.False(inventory.CanBePutInSlot(worn, 0));
}

static void PushCollectsDuplicateHeldBoxOnce()
{
    SetupServer();
    var box = CreateStorage(containerId: 1);
    FillPreservedItems(box, 10);

    // 双手持握的箱子同时出现在左右手槽位里
    var held = new SlotInventory { Slots = new[] { new[] { box.Item }, new[] { box.Item } } };
    List<ConditionStorage> boxes = ConditionStoragePush.CollectBoxes(held);

    Assert.Equal(1, boxes.Count);
    Assert.True(ReferenceEquals(box, boxes[0]));
}

static void TransferButtonIgnoresEmptyBox()
{
    SetupServer();
    var box = CreateStorage(containerId: 1);
    var containerInventory = new ItemInventory();
    containerInventory.Items.Add(box.Item);
    box.Item.ParentInventory = containerInventory;
    var targetContainer = new ItemContainer { Inventory = containerInventory };

    var heldItem = CreateItem(box, 50);
    var heldInventory = new ItemInventory();
    heldInventory.Items.Add(heldItem);
    heldItem.ParentInventory = heldInventory;
    var heldContainer = new Item { ID = 60, Prefab = new ItemPrefab("toolbox"), OwnInventory = heldInventory };
    heldInventory.Owner = heldContainer;

    var character = new Character
    {
        Inventory = new CharacterInventory { LeftHandItem = heldContainer }
    };
    Character.Controlled = character;
    try
    {
        var method = typeof(ItemContainerPatches).GetMethod("TransferHeldItemsToBoxes",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.True(method is not null);
        method!.Invoke(null, new object?[] { targetContainer });

        Assert.True(heldInventory.Items.Contains(heldItem));
        Assert.False(box.itemInventory!.Items.Contains(heldItem));
    }
    finally
    {
        Character.Controlled = null;
    }
}

static void SwappingBoxInSlotIsBlocked()
{
    SetupServer();
    var box = CreateStorage(containerId: 2);
    FillPreservedItems(box, 20);
    var outer = new Inventory();
    outer.Items.Add(box.Item);
    box.Item.ParentInventory = outer;
    var dragged = CreateItem(box, 50, new ItemPrefab("other"));
    var source = new Inventory();
    source.Items.Add(dragged);
    dragged.ParentInventory = source;

    bool result = true;
    Assert.False(InventoryPatches.TrySwappingPatch.Prefix(outer, 0, dragged, ref result));
    Assert.False(result);

    // 箱子自身库存上的交换同样被拦截
    result = true;
    Assert.False(InventoryPatches.TrySwappingPatch.Prefix(box.itemInventory!, 0, dragged, ref result));
    Assert.False(result);

    var plain = new Inventory();
    var plainItem = CreateItem(box, 51, new ItemPrefab("other"));
    plain.Items.Add(plainItem);
    plainItem.ParentInventory = plain;
    result = false;
    Assert.True(InventoryPatches.TrySwappingPatch.Prefix(plain, 0, dragged, ref result));
}

static void CreateServerContext(out ConditionStorage storage, out Inventory source,
    out ItemInventory target, out Item item, out Client client)
{
    SetupServer();
    storage = CreateStorage();
    source = new Inventory();
    target = storage.itemInventory!;
    item = CreateItem(storage, 2);
    source.Items.Add(item);
    item.ParentInventory = source;

    var character = new Character();
    character.AccessibleInventories.Add(target);
    character.AccessibleInventories.Add(source);
    character.InteractableItems.Add(item);
    client = new Client { Character = character };
}

static TestGameNetwork SetupClient()
{
    var network = new TestGameNetwork();
    Plugin.GameNetwork = network;
    GameMain.NetworkMember = new NetworkMember { IsClient = true };
    return network;
}

static TestGameNetwork SetupServer()
{
    var network = new TestGameNetwork();
    Plugin.GameNetwork = network;
    GameMain.NetworkMember = new NetworkMember { IsServer = true };
    return network;
}

static ConditionStorage CreateStorage(ushort containerId = 1)
{
    var target = new ItemInventory();
    var container = new Item
    {
        ID = containerId,
        Prefab = new ItemPrefab("stack-box"),
        OwnInventory = target,
        ContainerComponent = new ItemContainer()
    };
    target.Owner = container;
    target.Container = container.ContainerComponent;
    var storage = new ConditionStorage(container, new ContentXElement())
    {
        itemType = new ItemPrefab("test-item")
    };
    typeof(ConditionStorage).GetProperty("maxItemCount")!.SetValue(storage, 1024);
    container.Component = storage;
    Entity.Register(container);
    return storage;
}

static void FillPreservedItems(ConditionStorage storage, ushort firstId)
{
    for (ushort id = firstId; id < firstId + 7; id++)
    {
        var item = CreateItem(storage, id);
        storage.itemInventory!.Items.Add(item);
        item.ParentInventory = storage.itemInventory;
    }
}

static Item CreateItem(ConditionStorage storage, ushort id, ItemPrefab? prefab = null)
{
    var item = new Item { ID = id, Prefab = prefab ?? storage.itemType! };
    Entity.Register(item);
    return item;
}

static class Assert
{
    public static T Single<T>(IEnumerable<T> values)
    {
        var array = values.ToArray();
        if (array.Length != 1) { throw new Exception($"Expected one item, got {array.Length}."); }
        return array[0];
    }

    public static T IsType<T>(object value)
    {
        if (value is not T typed) { throw new Exception($"Expected {typeof(T).Name}, got {value.GetType().Name}."); }
        return typed;
    }

    public static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new Exception($"Expected {expected}, got {actual}.");
        }
    }

    public static void True(bool value)
    {
        if (!value) { throw new Exception("Expected true."); }
    }

    public static void False(bool value)
    {
        if (value) { throw new Exception("Expected false."); }
    }

    public static void Null(object? value)
    {
        if (value != null) { throw new Exception("Expected null."); }
    }
}

#endregion
