namespace Microsoft.Xna.Framework
{
    public struct Vector2
    {
        public Vector2(float x, float y)
        {
            X = x;
            Y = y;
        }

        public float X;

        public float Y;

        public static Vector2 Zero => new(0.0f, 0.0f);
    }
}

namespace Barotrauma
{
    using Barotrauma.Items.Components;
    using Barotrauma.Networking;
    using ItemIOFramework;
    using Microsoft.Xna.Framework;

    [AttributeUsage(AttributeTargets.Struct | AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class NetworkSerializeAttribute : Attribute
    {
        public int ArrayMaxSize { get; set; } = ushort.MaxValue;
    }

    public interface INetSerializableStruct;

    public enum IsPropertySaveable
    {
        No,
        Yes
    }

    [AttributeUsage(AttributeTargets.Property)]
    public sealed class SerializeAttribute : Attribute
    {
        public SerializeAttribute(int value, IsPropertySaveable isPropertySaveable, string? description = null) { }
        public SerializeAttribute(string value, IsPropertySaveable isPropertySaveable, string? description = null) { }
        public SerializeAttribute(bool value, IsPropertySaveable isPropertySaveable, string? description = null) { }
        public SerializeAttribute(float value, IsPropertySaveable isPropertySaveable, string? description = null) { }
    }

    [AttributeUsage(AttributeTargets.Property)]
    public sealed class EditableAttribute : Attribute
    {
        public int MinValueInt { get; set; }
        public int MaxValueInt { get; set; }
    }

    public readonly record struct Identifier(string Value)
    {
        public static Identifier Empty { get; } = new(string.Empty);
        public bool IsEmpty => string.IsNullOrEmpty(Value);
        public static implicit operator Identifier(string value) => new(value);
    }

    public static class Quality
    {
        public const int MaxQuality = 100;
    }

    public sealed class ContentXElement;

    public sealed class Camera;

    public interface IServerSerializable;

    public sealed class ItemPrefab(string identifier)
    {
        public string Identifier { get; } = identifier;

        public static ItemPrefab Find(string contentPackage, Identifier identifier) => new(identifier.Value);

        public int GetMaxStackSize(Inventory inventory) => 8;
    }

    public sealed class ScalableFont
    {
        public int MeasureCount { get; private set; }

        public Vector2 MeasureString(string text, bool removeExtraSpacing = false)
        {
            MeasureCount++;
            return new Vector2(50.0f, 20.0f);
        }
    }

    public class Entity
    {
        private static readonly Dictionary<ushort, Entity> entities = new();

        public ushort ID { get; set; }
        public bool Removed { get; set; }
        public static EntitySpawner Spawner { get; } = new();

        public static void Register(Entity entity) => entities[entity.ID] = entity;

        public static Entity? FindEntityByID(ushort id) => entities.GetValueOrDefault(id);
    }

    public sealed class EntitySpawner
    {
        public int SpawnQueueCount { get; private set; }

        public void AddItemToRemoveQueue(Item item) => item.IsInRemoveQueue = true;

        public void AddItemToSpawnQueue(ItemPrefab prefab, Inventory inventory, float? condition,
            int quality, bool spawnIfInventoryFull)
        {
            // 与原版一致：生成队列在客户端是空操作，客户端补不回代表物品
            if (GameMain.NetworkMember is { IsClient: true }) { return; }
            SpawnQueueCount++;
        }
    }

    public sealed class Item : Entity
    {
        public required ItemPrefab Prefab { get; init; }
        public object[] AllowedSlots { get; set; } = new[] { new object() };
        public Inventory? ParentInventory { get; set; }
        public Inventory? PreviousParentInventory { get; set; }
        public ItemInventory? OwnInventory { get; set; }
        public bool IsInRemoveQueue { get; set; }
        public bool IsStuckInHandSlot { get; set; }
        public float PositionUpdateInterval { get; set; } = float.PositiveInfinity;
        public int Quality { get; set; }
        public float Condition { get; set; } = 100.0f;
        public ConditionStorage? Component { get; set; }
        public int ContainerLookupCount { get; private set; }
        public ItemContainer? ContainerComponent { get; set; }
        public Pickable? PickableComponent { get; set; }
        public Holdable? HoldableComponent { get; set; }

        public T? GetComponent<T>() where T : class
        {
            if (typeof(T) == typeof(ItemContainer)) { ContainerLookupCount++; }
            return Component as T ?? ContainerComponent as T ?? PickableComponent as T ?? HoldableComponent as T;
        }

        public bool CanClientAccess(Client client) => client.Character?.CanInteractWith(this) ?? false;

        public bool IsInteractable(Character character) => character.InteractableItems.Contains(this);

        public void Drop(Character? dropper, bool createNetworkEvent = true, bool setTransform = true,
            bool ignoreStuckInHand = false)
        {
            // 与原版一致：Harmony 前缀先于方法体运行，丢弃补丁在移除之前登记本地取出
            ItemPatches.DropPatch.Prefix(this, dropper);
            // 丢弃通过库存的 RemoveItem 离开槽位，补丁才能拦截到取出
            ParentInventory?.RemoveItem(this);
            ParentInventory = null;
        }
    }

    public class Inventory
    {
        public List<Item> Items { get; } = new();
        public Entity? Owner { get; set; }
        public virtual int Capacity => 1;
        public const int MaxPossibleStackSize = 63;
        public int NetworkEventCount { get; private set; }
        public bool RejectPut { get; set; }

        public virtual IReadOnlyList<Item> GetItemsAt(int slotIndex) => Items;

        // 与原版 Inventory.SharedRead 一致：首片到达时清空其余槽位，所有槽位都收到 ID 才算完整
        public void SharedRead(IReadMessage msg, List<ushort>[] receivedItemIds, out bool readyToApply)
        {
            byte start = msg.ReadByte();
            byte end = msg.ReadByte();

            if (start == 0) { Array.Clear(receivedItemIds); }

            for (int i = start; i < end; i++)
            {
                var newItemIds = new List<ushort>();
                int itemCount = msg.ReadRangedInteger(0, MaxPossibleStackSize);
                for (int j = 0; j < itemCount; j++) { newItemIds.Add(msg.ReadUInt16()); }
                receivedItemIds[i] = newItemIds;
            }

            readyToApply = !receivedItemIds.Contains(null);
        }

        public virtual bool CanBePutInSlot(Item item, int slotIndex)
    {
        if (RejectPut) { return false; }

        // 与原版一致：槽位里已有物品时只接受同原型、同品质、没超堆叠上限的物品
        if (Items.Count == 0) { return true; }
        if (Items[0].Prefab.Identifier != item.Prefab.Identifier) { return false; }
        if (Items[0].Quality != item.Quality) { return false; }
        return Items.Count + 1 <= item.Prefab.GetMaxStackSize(this);
    }

        public virtual bool CanBePutInSlot(ItemPrefab prefab, int slotIndex) => !RejectPut;

        public virtual int HowManyCanBePut(ItemPrefab prefab, int slotIndex)
            => Math.Max(0, prefab.GetMaxStackSize(this) - Items.Count);

        public virtual bool TryPutItem(Item item, Character? user, bool createNetworkEvent = true)
        {
            // 与原版一致：先找到允许的槽位再写入；桩件只有一个槽位
            if (!CanBePutInSlot(item, 0)) { return false; }
            PutItem(item, 0, user, createNetworkEvent);
            return true;
        }

        public virtual bool TryPutItem(Item item, int slotIndex, bool allowSwapping, bool allowCombine,
            Character? user, bool createNetworkEvent)
        {
            // 与原版一致：已压缩物品在写入入口就被拒绝
            bool result = false;
            if (!InventoryPatches.TryPutItemPatch.Prefix(item, ref result)) { return result; }

            if (!CanBePutInSlot(item, slotIndex)) { return false; }
            PutItem(item, slotIndex, user, createNetworkEvent);
            return true;
        }

        // 与原版一致：所有 TryPutItem 重载最终都进入 PutItem，补丁也打在这里
        private void PutItem(Item item, int slotIndex, Character? user, bool createNetworkEvent)
        {
            if (!InventoryPatches.PutItemPatch.Prefix(this, slotIndex, item, out var state)) { return; }

            // 与原版一致：写入前先把物品从上一个库存里丢弃掉
            item.Drop(user, createNetworkEvent: createNetworkEvent && GameMain.NetworkMember is { IsServer: true });
            Items.Add(item);
            item.ParentInventory = this;

            InventoryPatches.PutItemPatch.Postfix(this, slotIndex, item, createNetworkEvent, state);
        }

        public virtual void RemoveItem(Item item)
        {
            InventoryPatches.RemoveItemPatch.Prefix(this, out var state, item);
            Items.Remove(item);
            item.ParentInventory = null;
            InventoryPatches.RemoveItemPatch.Postfix(item, state);
        }

        public virtual void CreateNetworkEvent() => NetworkEventCount++;
    }

    public sealed class ItemInventory : Inventory
    {
        public ItemContainer? Container { get; set; }

        public override void CreateNetworkEvent()
        {
            if (!InventoryClaimClientPatches.ItemInventoryCreateNetworkEventPatch.Prefix(this)) { return; }
            base.CreateNetworkEvent();
        }

        public override bool CanBePutInSlot(Item item, int slotIndex)
        {
            bool result = false;
            if (!InventoryPatches.CanBePutInSlotPatch.Prefix(this, slotIndex, ref result)) { return result; }
            if (!base.CanBePutInSlot(item, slotIndex)) { return false; }

            // 与原版一致：物品库存的槽位检查还要受容器堆叠上限约束
            return Container == null || Items.Count < Container.GetMaxStackSize(slotIndex);
        }

        public override bool CanBePutInSlot(ItemPrefab prefab, int slotIndex)
        {
            bool result = false;
            if (!InventoryPatches.CanBePutInSlotPrefabPatch.Prefix(this, slotIndex, ref result)) { return result; }
            if (!base.CanBePutInSlot(prefab, slotIndex)) { return false; }

            return Container == null || Items.Count < Container.GetMaxStackSize(slotIndex);
        }

        public override int HowManyCanBePut(ItemPrefab prefab, int slotIndex)
        {
            int result = 0;
            if (!InventoryPatches.HowManyCanBePutPatch.Prefix(this, slotIndex, ref result)) { return result; }

            // 与原版一致：堆叠上限取物品原型与容器槽位中较小的一个
            int maxStackSize = Container == null
                ? prefab.GetMaxStackSize(this)
                : Math.Min(prefab.GetMaxStackSize(this), Container.GetMaxStackSize(slotIndex));
            return Math.Max(0, maxStackSize - Items.Count);
        }
    }

    /// <summary>按槽位分开保存物品的库存，用来测试跨多个槽位的库存声明。</summary>
    public sealed class SlotInventory : Inventory
    {
        public Item[][] Slots { get; set; } = [];

        public override int Capacity => Slots.Length;

        public override IReadOnlyList<Item> GetItemsAt(int slotIndex) => Slots[slotIndex];
    }

    public sealed class ItemContainer
    {
        public int GetMaxStackSize(int slotIndex) => 8;
    }

    public sealed class Character
    {
        public static Character? Controlled { get; set; }

        public HashSet<Inventory> AccessibleInventories { get; } = new();
        public HashSet<Item> InteractableItems { get; } = new();

        public bool CanAccessInventory(Inventory inventory, CharacterInventory.AccessLevel accessLevel)
            => AccessibleInventories.Contains(inventory);

        public bool CanInteractWith(Item item) => InteractableItems.Contains(item);
    }

    public static class CharacterInventory
    {
        public enum AccessLevel
        {
            AllowBotsAndPets
        }
    }

    public sealed class NetworkMember
    {
        public bool IsClient { get; init; }
        public bool IsServer { get; init; }
    }

    public static class GameMain
    {
        public static NetworkMember? NetworkMember { get; set; }
    }
}

namespace Barotrauma.Networking
{
    public interface IReadMessage
    {
        byte ReadByte();

        int ReadRangedInteger(int min, int max);

        ushort ReadUInt16();
    }

    /// <summary>
    /// 一条库存声明分片，布局与原版 SharedWrite 一致：
    /// 起始槽位、结束槽位，然后每个槽位依次是物品数量和物品 ID。
    /// </summary>
    public sealed class ClaimChunk(byte start, byte end, params ushort[][] slotItemIds) : IReadMessage
    {
        private readonly Queue<(byte Kind, int Value)> tokens = BuildTokens(start, end, slotItemIds);

        private static Queue<(byte Kind, int Value)> BuildTokens(byte start, byte end, ushort[][] slotItemIds)
        {
            var tokens = new Queue<(byte, int)>();
            tokens.Enqueue((0, start));
            tokens.Enqueue((0, end));
            foreach (ushort[] itemIds in slotItemIds)
            {
                tokens.Enqueue((1, itemIds.Length));
                foreach (ushort itemId in itemIds) { tokens.Enqueue((2, itemId)); }
            }
            return tokens;
        }

        private int Take(byte kind)
        {
            var (tokenKind, value) = tokens.Dequeue();
            if (tokenKind != kind) { throw new Exception($"ClaimChunk: expected token kind {kind}, got {tokenKind}."); }
            return value;
        }

        public byte ReadByte() => (byte)Take(0);

        public int ReadRangedInteger(int min, int max) => Take(1);

        public ushort ReadUInt16() => (ushort)Take(2);
    }

    public sealed class Client
    {
        public string Name { get; set; } = "test-client";
        public Character? Character { get; set; }
    }
}

namespace Barotrauma.Items.Components
{
    public class ItemComponent
    {
        public interface IEventData;

        protected ItemComponent(Item item, ContentXElement element)
        {
            Item = item;
        }

        public Item Item { get; }
        public bool IsActive { get; set; }

        public virtual void Update(float deltaTime, Camera cam) { }
    }

    public sealed class Pickable
    {
        public bool IsAttached { get; set; }
        public bool PickingDone { get; set; }
    }

    public class Holdable
    {
        public bool CanBeDeattachedResult { get; set; } = true;
        public bool CanBeDeattached() => CanBeDeattachedResult;
    }
}

namespace Barotrauma.Plugins
{
    using Barotrauma.Networking;

    public delegate void ServerNetworkHandlerDelegate<in T>(T data, Client client) where T : INetSerializableStruct;

    public interface IGameNetwork
    {
        void RegisterNetworkHeaders<TEnum>() where TEnum : Enum;
        void RegisterHandler<TEnum, TData>(TEnum header, ServerNetworkHandlerDelegate<TData> handler)
            where TEnum : Enum
            where TData : INetSerializableStruct;
        void Send<TEnum, TData>(TEnum header, TData data)
            where TEnum : Enum
            where TData : INetSerializableStruct;
    }

    public sealed class TestGameNetwork : IGameNetwork
    {
        public List<(object Header, object Data)> Sent { get; } = new();

        public void RegisterNetworkHeaders<TEnum>() where TEnum : Enum { }

        public void RegisterHandler<TEnum, TData>(TEnum header, ServerNetworkHandlerDelegate<TData> handler)
            where TEnum : Enum
            where TData : INetSerializableStruct
        {
        }

        public void Send<TEnum, TData>(TEnum header, TData data)
            where TEnum : Enum
            where TData : INetSerializableStruct
        {
            Sent.Add((header, data));
        }
    }
}

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class HarmonyPatchAttribute : Attribute;

    public static class AccessTools
    {
        public static System.Reflection.MethodBase Method(Type type, string name, Type[]? parameters = null) => null!;
    }
}

namespace Barotrauma
{
    public static class Submarine
    {
        public static bool Unloading { get; set; }
    }
}

namespace ItemIOFramework
{
    using Barotrauma;
    using Barotrauma.Plugins;

    public static class Plugin
    {
        public static IGameNetwork GameNetwork { get; set; } = new TestGameNetwork();
        public static TestDebugConsole DebugConsole { get; } = new();
    }

    public sealed class TestDebugConsole
    {
        public List<string> Warnings { get; } = new();
        public void ThrowError(string message) => throw new InvalidOperationException(message);
        public void AddWarning(string message) => Warnings.Add(message);
    }

    public partial class ConditionStorage
    {
        public int SyncEventCount { get; private set; }

        partial void CreateSyncItemCountEvent() => SyncEventCount++;

        public void TestPut(Item item) => OnItemPut(item);
    }
}
