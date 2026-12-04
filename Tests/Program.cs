using System.Collections.Immutable;
using Barotrauma;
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
    ("total count includes stacked and representative items", TotalCountIncludesBoth),

    // 客户端批量上报
    ("empty box batch includes representatives and absorbed items", EmptyBoxBatchIncludesAllPutItems),
    ("client splits pending batches at 1024 items", ClientSplitsOversizedBatch),
    ("client handles one hundred consecutive compressions in one batch", ClientHandlesHighThroughput),
    ("client batches absorbed item ids until update", ClientBatchesAbsorbedItemIds),
    ("client sends the absorbed item id", ClientSendsAbsorbedItemId),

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
    ("internal removal suppression is scoped to one item", InternalRemovalSuppressionIsScoped),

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
    ("server rejects a full stack without dropping the item", ServerRejectsFullStack),
    ("server rejects a full target slot without dropping the item", ServerRejectsTargetSlot)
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
    Assert.Equal(0, ConditionStorageState.PlanStore(10, 1024, 6, 7).AbsorbCount);
    Assert.Equal(0, ConditionStorageState.PlanStore(10, 1024, 7, 7).AbsorbCount);
}

static void StorePlanAbsorbsExcess()
{
    var plan = ConditionStorageState.PlanStore(10, 1024, 10, 7);
    Assert.Equal(3, plan.AbsorbCount);
    Assert.Equal(13, plan.NewCount);
}

static void StorePlanClampsAtCapacity()
{
    var plan = ConditionStorageState.PlanStore(1022, 1024, 10, 7);
    Assert.Equal(2, plan.AbsorbCount);
    Assert.Equal(1024, plan.NewCount);
    Assert.Equal(0, ConditionStorageState.PlanStore(1024, 1024, 10, 7).AbsorbCount);
}

static void TakePlanSpawnsMissing()
{
    var plan = ConditionStorageState.PlanTake(10, 6, 7);
    Assert.Equal(1, plan.SpawnCount);
    Assert.Equal(9, plan.NewCount);
    Assert.Equal(0, ConditionStorageState.PlanTake(10, 7, 7).SpawnCount);
}

static void TakePlanClampsAtCount()
{
    var plan = ConditionStorageState.PlanTake(1, 0, 7);
    Assert.Equal(1, plan.SpawnCount);
    Assert.Equal(0, plan.NewCount);
    Assert.Equal(1, ConditionStorageState.PlanTake(10, 0, 7).SpawnCount);
    Assert.Equal(9, ConditionStorageState.PlanTake(10, 0, 7).NewCount);
}

static void TotalCountIncludesBoth()
{
    Assert.Equal(17, ConditionStorageState.GetTotalCount(10, 7));
}

#endregion

#region 客户端批量上报

static void EmptyBoxBatchIncludesAllPutItems()
{
    var network = new TestGameNetwork();
    Plugin.GameNetwork = network;
    GameMain.NetworkMember = new NetworkMember { IsClient = true };
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;

    for (ushort id = 100; id < 132; id++)
    {
        var item = CreateItem(storage, id);
        inventory.Items.Add(item);
        item.ParentInventory = inventory;
        storage.OnPutItemDone(null, item, trackForNetwork: true);
    }

    Assert.Equal(25, storage.currentItemCount);
    Assert.Equal(7, inventory.Items.Count);
    storage.Update(0.0f, new Camera());
    var request = Assert.Single(network.Sent);
    var data = Assert.IsType<StoreBatchRequest>(request.Data);
    Assert.Equal(32, data.ItemIds.Length);
    Assert.Equal((ushort)100, data.ItemIds[0]);
    Assert.Equal((ushort)131, data.ItemIds[^1]);
}

static void ClientSplitsOversizedBatch()
{
    var network = new TestGameNetwork();
    Plugin.GameNetwork = network;
    GameMain.NetworkMember = new NetworkMember { IsClient = true };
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
        storage.OnPutItemDone(null, item, trackForNetwork: true);
    }

    storage.Update(0.0f, new Camera());

    Assert.Equal(2, network.Sent.Count);
    Assert.Equal(StoreBatchRequest.MaxBatchSize, Assert.IsType<StoreBatchRequest>(network.Sent[0].Data).ItemIds.Length);
    Assert.Equal(76, Assert.IsType<StoreBatchRequest>(network.Sent[1].Data).ItemIds.Length);
    Assert.Equal(1UL, Assert.IsType<StoreBatchRequest>(network.Sent[0].Data).OperationId);
    Assert.Equal(2UL, Assert.IsType<StoreBatchRequest>(network.Sent[1].Data).OperationId);
}

static void ClientHandlesHighThroughput()
{
    var network = new TestGameNetwork();
    Plugin.GameNetwork = network;
    GameMain.NetworkMember = new NetworkMember { IsClient = true };
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);

    for (int i = 0; i < 100; i++)
    {
        var item = CreateItem(storage, (ushort)(1000 + i));
        inventory.Items.Add(item);
        item.ParentInventory = inventory;
        storage.OnPutItemDone(null, item, trackForNetwork: true);
        Assert.Equal(7, inventory.Items.Count);
    }

    Assert.Equal(110, storage.currentItemCount);
    storage.Update(0.0f, new Camera());
    var request = Assert.Single(network.Sent);
    Assert.Equal(100, Assert.IsType<StoreBatchRequest>(request.Data).ItemIds.Length);
}

static void ClientBatchesAbsorbedItemIds()
{
    var network = new TestGameNetwork();
    Plugin.GameNetwork = network;
    GameMain.NetworkMember = new NetworkMember { IsClient = true };
    var storage = CreateStorage();
    var first = CreateItem(storage, 2);
    var second = CreateItem(storage, 3);

    storage.TestPut(first);
    storage.TestPut(second);
    Assert.Equal(0, network.Sent.Count);

    storage.Update(0.0f, new Camera());

    var request = Assert.Single(network.Sent);
    Assert.Equal("StoreBatch", request.Header.ToString());
    var data = Assert.IsType<StoreBatchRequest>(request.Data);
    Assert.Equal(1, data.ContainerId);
    Assert.Equal(2, data.ItemIds.Length);
    Assert.Equal((ushort)2, data.ItemIds[0]);
    Assert.Equal((ushort)3, data.ItemIds[1]);
}

static void ClientSendsAbsorbedItemId()
{
    var network = new TestGameNetwork();
    Plugin.GameNetwork = network;
    GameMain.NetworkMember = new NetworkMember { IsClient = true };
    var storage = CreateStorage();
    var item = CreateItem(storage, 2);

    storage.TestPut(item);
    Assert.Equal(0, network.Sent.Count);
    storage.Update(0.0f, new Camera());

    var request = Assert.Single(network.Sent);
    Assert.Equal("StoreBatch", request.Header.ToString());
    var data = Assert.IsType<StoreBatchRequest>(request.Data);
    Assert.Equal(1, data.ContainerId);
    Assert.Equal(item.ID, data.ItemIds[0]);
}

#endregion

#region 服务端批量接收

static void EmptyBoxBatchAfterVanillaState()
{
    var context = CreateServerContext(out var storage, out var source, out var target, out var first, out var client);
    var ids = ImmutableArray.CreateBuilder<ushort>();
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

    ConditionStorageNetworkServer.HandleStoreBatch(new StoreBatchRequest(1, 1, ids.ToImmutable()), client);

    Assert.Equal(25, storage.currentItemCount);
    Assert.Equal(7, target.Items.Count);
    Assert.Equal(0, source.Items.Count);
    Assert.Equal((ushort)2, target.Items[0].ID);
    Assert.Equal((ushort)8, target.Items[6].ID);
}

static void ServerHandlesLargeBatch()
{
    var context = CreateServerContext(out var storage, out var source, out var target, out var first, out var client);
    var ids = ImmutableArray.CreateBuilder<ushort>();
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
        new StoreBatchRequest(1, 1, ids.ToImmutable()), client);

    Assert.Equal(7, target.Items.Count);
    Assert.Equal(58, storage.currentItemCount);
    Assert.Equal(65, ConditionStorageState.GetTotalCount(storage.currentItemCount, target.Items.Count));
    Assert.Equal(0, source.Items.Count);
    Assert.Equal(1, target.NetworkEventCount);
    Assert.Equal(1, source.NetworkEventCount);
    Assert.Equal(1, storage.SyncEventCount);
}

static void ServerBatchStoresTwenty()
{
    GameMain.NetworkMember = new NetworkMember { IsServer = true };
    var storage = CreateStorage();
    var target = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    var source = new Inventory();
    var character = new Character();
    character.AccessibleInventories.Add(target);
    character.AccessibleInventories.Add(source);
    var ids = ImmutableArray.CreateBuilder<ushort>();
    for (ushort id = 100; id < 120; id++)
    {
        var item = CreateItem(storage, id);
        source.Items.Add(item);
        item.ParentInventory = source;
        character.InteractableItems.Add(item);
        ids.Add(id);
    }
    var client = new Client { Character = character };

    ConditionStorageNetworkServer.HandleStoreBatch(new StoreBatchRequest(1, 1, ids.ToImmutable()), client);

    Assert.Equal(30, storage.currentItemCount);
    Assert.Equal(7, target.Items.Count);
    Assert.Equal(0, source.Items.Count);
    Assert.Equal(1, storage.SyncEventCount);
}

static void ServerReportsPartialRejection()
{
    GameMain.NetworkMember = new NetworkMember { IsServer = true };
    Plugin.DebugConsole.Warnings.Clear();
    var storage = CreateStorage();
    var target = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    var source = new Inventory();
    var character = new Character();
    character.AccessibleInventories.Add(target);
    character.AccessibleInventories.Add(source);
    var ids = ImmutableArray.CreateBuilder<ushort>();
    for (ushort id = 100; id < 120; id++)
    {
        var item = CreateItem(storage, id);
        source.Items.Add(item);
        item.ParentInventory = source;
        if (id < 115) { character.InteractableItems.Add(item); }
        ids.Add(id);
    }
    var client = new Client { Character = character };

    ConditionStorageNetworkServer.HandleStoreBatch(new StoreBatchRequest(1, 1, ids.ToImmutable()), client);

    Assert.Equal(25, storage.currentItemCount);
    Assert.Equal(5, source.Items.Count);
    var warning = Assert.Single(Plugin.DebugConsole.Warnings);
    Assert.True(warning.Contains("accepted=15"));
    Assert.True(warning.Contains("NotInteractablex5"));
}

static void ServerProcessesStoreBatch()
{
    var context = CreateServerContext(out var storage, out var source, out var target, out var first, out var client);
    var second = CreateItem(storage, 3);
    source.Items.Add(second);
    second.ParentInventory = source;
    client.Character!.InteractableItems.Add(second);
    var request = new StoreBatchRequest(1, 1, ImmutableArray.Create(first.ID, second.ID));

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
    var context = CreateServerContext(out var storage, out var source, out var target, out var first, out var client);
    var second = CreateItem(storage, 3);
    source.Items.Add(second);
    second.ParentInventory = source;
    client.Character!.InteractableItems.Add(second);
    var request = new StoreBatchRequest(7, 1, ImmutableArray.Create(first.ID));

    ConditionStorageNetworkServer.HandleStoreBatch(request, client);
    ConditionStorageNetworkServer.HandleStoreBatch(new StoreBatchRequest(7, 1,
        ImmutableArray.Create(first.ID, second.ID)), client);

    Assert.True(target.Items.Contains(first));
    Assert.False(target.Items.Contains(second));
    Assert.True(source.Items.Contains(second));
    Assert.Equal(1, target.NetworkEventCount);
}

static void ServerIgnoresEmptyBatch()
{
    var context = CreateServerContext(out var storage, out _, out var target, out _, out var client);

    ConditionStorageNetworkServer.HandleStoreBatch(
        new StoreBatchRequest(1, 1, ImmutableArray<ushort>.Empty), client);

    Assert.Equal(0, storage.SyncEventCount);
    Assert.Equal(0, target.NetworkEventCount);
}

static void ServerRejectsOversizedBatch()
{
    var context = CreateServerContext(out var storage, out _, out var target, out _, out var client);
    var ids = ImmutableArray.CreateRange(Enumerable.Repeat((ushort)0, StoreBatchRequest.MaxBatchSize + 1));

    ConditionStorageNetworkServer.HandleStoreBatch(new StoreBatchRequest(1, 1, ids), client);

    Assert.Equal(0, storage.SyncEventCount);
    Assert.Equal(0, target.NetworkEventCount);
}

static void AccessDenialSendsCorrection()
{
    var context = CreateServerContext(out var storage, out _, out var target, out var first, out var client);
    client.Character!.AccessibleInventories.Remove(target);

    ConditionStorageNetworkServer.HandleStoreBatch(
        new StoreBatchRequest(1, 1, ImmutableArray.Create(first.ID)), client);

    Assert.Equal(1, storage.SyncEventCount);
    Assert.Equal(1, target.NetworkEventCount);
}

#endregion

#region 库存补丁

static void PutPatchRejectsAbsorbedItem()
{
    GameMain.NetworkMember = new NetworkMember { IsServer = true };
    var storage = CreateStorage();
    var item = CreateItem(storage, 2);
    ConditionStorageAbsorbedItems.Mark(item);

    bool run = InventoryPatches.PutItemPatch.Prefix(storage.itemInventory!, null, 0, item, true, out var state);

    Assert.False(run);
    Assert.True(state is null);
}

static void PutPatchWaitsForActualInsert()
{
    GameMain.NetworkMember = new NetworkMember { IsServer = true };
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    var item = CreateItem(storage, 20);

    bool run = InventoryPatches.PutItemPatch.Prefix(inventory, null, 0, item, true, out var state);
    Assert.True(run);
    InventoryPatches.PutItemPatch.Postfix(state);
    Assert.Equal(10, storage.currentItemCount);

    inventory.Items.Add(item);
    item.ParentInventory = inventory;
    InventoryPatches.PutItemPatch.Postfix(state);
    Assert.Equal(11, storage.currentItemCount);
}

static void RemovePatchWaitsForActualRemoval()
{
    GameMain.NetworkMember = new NetworkMember { IsServer = true };
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    var item = inventory.Items[0];

    bool run = InventoryPatches.RemoveItemPatch.Prefix(inventory, out var state, item);
    Assert.True(run);
    InventoryPatches.RemoveItemPatch.Postfix(state);
    Assert.Equal(10, storage.currentItemCount);

    inventory.RemoveItem(item);
    InventoryPatches.RemoveItemPatch.Postfix(state);
    Assert.Equal(9, storage.currentItemCount);
}

static void AbsorbedItemReplayIsRejected()
{
    GameMain.NetworkMember = new NetworkMember { IsServer = true };
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    var absorbed = CreateItem(storage, 20);
    inventory.Items.Add(absorbed);
    absorbed.ParentInventory = inventory;

    storage.OnPutItemDone(null);

    Assert.True(ConditionStorageAbsorbedItems.Contains(absorbed));
    Assert.False(ConditionStorageAbsorbedItems.CanPutOnServer(absorbed));
    GameMain.NetworkMember = new NetworkMember { IsClient = true };
    Assert.True(ConditionStorageAbsorbedItems.CanPutOnServer(absorbed));
}

#endregion

#region 压缩与取出补偿

static void TakeRepresentativeUsesPlan()
{
    GameMain.NetworkMember = new NetworkMember { IsServer = true };
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    int spawnsBefore = Entity.Spawner.SpawnQueueCount;

    inventory.RemoveItem(inventory.Items[0]);
    storage.OnRemoveItemDone();

    Assert.Equal(9, storage.currentItemCount);
    Assert.Equal(spawnsBefore + 1, Entity.Spawner.SpawnQueueCount);
}

static void ClientCompressionSupportsConsecutiveItems()
{
    var network = new TestGameNetwork();
    Plugin.GameNetwork = network;
    GameMain.NetworkMember = new NetworkMember { IsClient = true };
    var storage = CreateStorage();
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);

    for (ushort id = 20; id <= 21; id++)
    {
        var item = CreateItem(storage, id);
        storage.itemInventory!.Items.Add(item);
        item.ParentInventory = storage.itemInventory;

        storage.OnPutItemDone(null, item, trackForNetwork: true);

        Assert.Equal(11 + id - 20, storage.currentItemCount);
        Assert.Equal(7, storage.itemInventory.Items.Count);
    }

    storage.Update(0.0f, new Camera());
    var request = Assert.Single(network.Sent);
    var data = Assert.IsType<StoreBatchRequest>(request.Data);
    Assert.Equal(2, data.ItemIds.Length);
    Assert.Equal((ushort)20, data.ItemIds[0]);
    Assert.Equal((ushort)21, data.ItemIds[1]);
}

static void ServerCompressionIncrementsCount()
{
    var network = new TestGameNetwork();
    Plugin.GameNetwork = network;
    GameMain.NetworkMember = new NetworkMember { IsServer = true };
    var storage = CreateStorage();
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    var item = CreateItem(storage, 20);
    storage.itemInventory!.Items.Add(item);
    item.ParentInventory = storage.itemInventory;

    storage.OnPutItemDone(null);

    Assert.Equal(11, storage.currentItemCount);
    Assert.Equal(7, storage.itemInventory.Items.Count);
    Assert.Equal(0, network.Sent.Count);
}

static void BulkCompressionAbsorbsAllExcess()
{
    var network = new TestGameNetwork();
    Plugin.GameNetwork = network;
    GameMain.NetworkMember = new NetworkMember { IsClient = true };
    var storage = CreateStorage();
    var inventory = storage.itemInventory!;
    storage.currentItemCount = 10;
    FillPreservedItems(storage, 10);
    for (ushort id = 20; id <= 22; id++)
    {
        var item = CreateItem(storage, id);
        inventory.Items.Add(item);
        item.ParentInventory = inventory;
        storage.OnPutItemDone(null, item, trackForNetwork: true);
    }

    Assert.Equal(13, storage.currentItemCount);
    Assert.Equal(7, inventory.Items.Count);
    storage.Update(0.0f, new Camera());
    var request = Assert.Single(network.Sent);
    Assert.Equal(3, Assert.IsType<StoreBatchRequest>(request.Data).ItemIds.Length);
}

static void UnchangedCountDoesNotResync()
{
    GameMain.NetworkMember = new NetworkMember { IsServer = true };
    var storage = CreateStorage();
    storage.currentItemCount = 10;

    storage.Update(0.0f, new Camera());
    storage.Update(0.0f, new Camera());
    storage.currentItemCount = 10;
    storage.Update(0.0f, new Camera());
    Assert.Equal(1, storage.SyncEventCount);

    storage.currentItemCount = 11;
    storage.Update(0.0f, new Camera());
    Assert.Equal(2, storage.SyncEventCount);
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

#endregion

#region 服务端单物品校验

static void ServerRejectsAttachedPickup()
{
    var context = CreateServerContext(out _, out var source, out var target, out var item, out var client);
    item.PickableComponent = new Barotrauma.Items.Components.Pickable
    {
        IsAttached = true,
        PickingDone = false
    };

    ConditionStorageNetworkServer.HandleStoreBatch(
        new StoreBatchRequest(1, 1, ImmutableArray.Create(item.ID)), client);

    Assert.False(target.Items.Contains(item));
    Assert.True(source.Items.Contains(item));
}

static void ServerRejectsAttachedHoldable()
{
    var context = CreateServerContext(out _, out var source, out var target, out var item, out var client);
    item.HoldableComponent = new Barotrauma.Items.Components.Holdable { CanBeDeattachedResult = false };

    ConditionStorageNetworkServer.HandleStoreBatch(
        new StoreBatchRequest(1, 1, ImmutableArray.Create(item.ID)), client);

    Assert.False(target.Items.Contains(item));
    Assert.True(source.Items.Contains(item));
}

static void ServerMovesAuthorizedItem()
{
    var context = CreateServerContext(out var storage, out var source, out var target, out var item, out var client);
    ConditionStorageNetworkServer.HandleStoreItem(new StoreItemRequest(1, item.ID), client);

    Assert.True(target.Items.Contains(item));
    Assert.False(source.Items.Contains(item));
    Assert.Equal(1, target.NetworkEventCount);
    Assert.Equal(1, source.NetworkEventCount);
}

static void ServerAcceptsPreviouslyDroppedItem()
{
    var context = CreateServerContext(out _, out var source, out var target, out var item, out var client);
    item.ParentInventory = null;
    item.PreviousParentInventory = source;

    ConditionStorageNetworkServer.HandleStoreItem(new StoreItemRequest(1, item.ID), client);

    Assert.True(target.Items.Contains(item));
    Assert.Equal(1, source.NetworkEventCount);
}

static void ServerRejectsRemovedItem()
{
    var context = CreateServerContext(out _, out var source, out var target, out var item, out var client);
    item.Removed = true;

    ConditionStorageNetworkServer.HandleStoreItem(new StoreItemRequest(1, item.ID), client);

    Assert.False(target.Items.Contains(item));
    Assert.True(source.Items.Contains(item));
}

static void ServerRejectsQueuedItem()
{
    var context = CreateServerContext(out _, out var source, out var target, out var item, out var client);
    item.IsInRemoveQueue = true;

    ConditionStorageNetworkServer.HandleStoreItem(new StoreItemRequest(1, item.ID), client);

    Assert.False(target.Items.Contains(item));
    Assert.True(source.Items.Contains(item));
}

static void ServerRejectsDifferentPrefab()
{
    var context = CreateServerContext(out var storage, out var source, out var target, out _, out var client);
    var item = CreateItem(storage, 2, new ItemPrefab("other"));
    source.Items.Add(item);
    item.ParentInventory = source;

    ConditionStorageNetworkServer.HandleStoreItem(new StoreItemRequest(1, item.ID), client);

    Assert.False(target.Items.Contains(item));
    Assert.True(source.Items.Contains(item));
}

static void ServerRejectsTargetAccess()
{
    var context = CreateServerContext(out _, out var source, out var target, out var item, out var client);
    client.Character!.AccessibleInventories.Remove(target);

    ConditionStorageNetworkServer.HandleStoreItem(new StoreItemRequest(1, item.ID), client);

    Assert.False(target.Items.Contains(item));
    Assert.True(source.Items.Contains(item));
}

static void ServerRejectsInteractAccess()
{
    var context = CreateServerContext(out _, out var source, out var target, out var item, out var client);
    client.Character!.InteractableItems.Clear();

    ConditionStorageNetworkServer.HandleStoreItem(new StoreItemRequest(1, item.ID), client);

    Assert.False(target.Items.Contains(item));
    Assert.True(source.Items.Contains(item));
}

static void ServerRejectsFullStack()
{
    var context = CreateServerContext(out var storage, out var source, out var target, out var item, out var client);
    storage.currentItemCount = 1024;

    ConditionStorageNetworkServer.HandleStoreItem(new StoreItemRequest(1, item.ID), client);

    Assert.False(target.Items.Contains(item));
    Assert.True(source.Items.Contains(item));
}

static void ServerRejectsTargetSlot()
{
    var context = CreateServerContext(out _, out var source, out var target, out var item, out var client);
    target.RejectPut = true;

    ConditionStorageNetworkServer.HandleStoreItem(new StoreItemRequest(1, item.ID), client);

    Assert.False(target.Items.Contains(item));
    Assert.True(source.Items.Contains(item));
    Assert.True(ReferenceEquals(source, item.ParentInventory));
}

#endregion

#region 测试辅助

static ServerContext CreateServerContext(out ConditionStorage storage, out Inventory source,
    out ItemInventory target, out Item item, out Client client)
{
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
    return default;
}

static ConditionStorage CreateStorage()
{
    var target = new ItemInventory();
    var container = new Item
    {
        ID = 1,
        Prefab = new ItemPrefab("stack-box"),
        OwnInventory = target,
        ContainerComponent = new ItemContainer()
    };
    target.Owner = container;
    var storage = new ConditionStorage(container, new ContentXElement())
    {
        itemType = new ItemPrefab("test-item")
    };
    typeof(ConditionStorage).GetProperty("maxItemCount")!.SetValue(storage, 1024);
    target.Storage = storage;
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

readonly record struct ServerContext;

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
}

#endregion
