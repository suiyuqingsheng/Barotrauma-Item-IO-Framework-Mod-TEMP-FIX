namespace Microsoft.Xna.Framework
{
    public struct Vector2;
}

namespace Barotrauma
{
    using Barotrauma.Items.Components;
    using Barotrauma.Networking;
    using ItemIOFramework;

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
        public float MinValue { get; set; }
        public float MaxValue { get; set; }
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
        public ItemContainer? ContainerComponent { get; set; }
        public Pickable? PickableComponent { get; set; }
        public Holdable? HoldableComponent { get; set; }

        public T? GetComponent<T>() where T : class =>
            Component as T ?? ContainerComponent as T ?? PickableComponent as T ?? HoldableComponent as T;

        public bool CanClientAccess(Client client) => client.Character?.CanInteractWith(this) ?? false;

        public bool IsInteractable(Character character) => character.InteractableItems.Contains(this);

        public void Drop(Character? dropper, bool createNetworkEvent = true, bool setTransform = true)
        {
            ParentInventory?.Items.Remove(this);
            ParentInventory = null;
        }
    }

    public class Inventory
    {
        public List<Item> Items { get; } = new();
        public Entity? Owner { get; set; }
        public int Capacity => 1;
        public const int MaxPossibleStackSize = 63;
        public int NetworkEventCount { get; private set; }
        public bool RejectPut { get; set; }

        public IReadOnlyList<Item> GetItemsAt(int slotIndex) => Items;

        public bool CanBePutInSlot(Item item, int slotIndex) => !RejectPut;

        public virtual bool TryPutItem(Item item, Character? user, bool createNetworkEvent = true)
        {
            if (RejectPut) { return false; }
            Items.Add(item);
            item.ParentInventory = this;
            return true;
        }

        public virtual bool TryPutItem(Item item, int slotIndex, bool allowSwapping, bool allowCombine,
            Character? user, bool createNetworkEvent)
        {
            if (RejectPut) { return false; }
            Items.Add(item);
            item.ParentInventory = this;
            return true;
        }

        public void RemoveItem(Item item) => Items.Remove(item);

        public void CreateNetworkEvent() => NetworkEventCount++;
    }

    public sealed class ItemInventory : Inventory
    {
        public ConditionStorage? Storage { get; set; }

        public override bool TryPutItem(Item item, int slotIndex, bool allowSwapping, bool allowCombine,
            Character? user, bool createNetworkEvent)
        {
            if (Storage == null) { return base.TryPutItem(item, slotIndex, allowSwapping, allowCombine, user, createNetworkEvent); }

            bool run = InventoryPatches.PutItemPatch.Prefix(this, user, slotIndex, item, createNetworkEvent, out var state);
            if (!run) { return false; }
            if (!base.TryPutItem(item, slotIndex, allowSwapping, allowCombine, user, createNetworkEvent)) { return false; }
            InventoryPatches.PutItemPatch.Postfix(state);
            return true;
        }
    }

    public sealed class ItemContainer
    {
        public int GetMaxStackSize(int slotIndex) => 8;
    }

    public sealed class Character
    {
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

    public static class DebugConsole
    {
        public static List<string> Warnings { get; } = new();
        public static void AddWarning(string message) => Warnings.Add(message);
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
