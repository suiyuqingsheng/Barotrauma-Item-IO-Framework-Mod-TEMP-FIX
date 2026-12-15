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
        public static Vector2 One => new(1.0f, 1.0f);

        public Point ToPoint() => new((int)X, (int)Y);

        public static Vector2 operator +(Vector2 a, Vector2 b) => new(a.X + b.X, a.Y + b.Y);
        public static Vector2 operator -(Vector2 a, Vector2 b) => new(a.X - b.X, a.Y - b.Y);
        public static Vector2 operator *(Vector2 a, float s) => new(a.X * s, a.Y * s);
        public static Vector2 operator *(Vector2 a, Vector2 b) => new(a.X * b.X, a.Y * b.Y);
    }

    public static class MathHelper
    {
        public const float TwoPi = MathF.PI * 2.0f;
    }

    public struct Point
    {
        public Point(int x, int y)
        {
            X = x;
            Y = y;
        }

        public int X;
        public int Y;

        public Vector2 ToVector2() => new(X, Y);

        public static Point operator +(Point a, Point b) => new(a.X + b.X, a.Y + b.Y);
    }

    public struct Color
    {
        public byte R, G, B, A;

        public static Color White => new() { R = 255, G = 255, B = 255, A = 255 };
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

    public enum InvSlotType
    {
        Any,
        LeftHand,
        RightHand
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

        public Microsoft.Xna.Framework.Graphics.Sprite? InventoryIcon { get; set; }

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

    public class MapEntity : Entity
    {
    }

    public sealed class Item : MapEntity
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
        public Fabricator? FabricatorComponent { get; set; }
        public System.Collections.Generic.List<MapEntity> linkedTo { get; } = new();
        public Microsoft.Xna.Framework.Graphics.Sprite? Sprite { get; set; }
        public Microsoft.Xna.Framework.Color SpriteColor { get; set; } = Microsoft.Xna.Framework.Color.White;
        public Microsoft.Xna.Framework.Color InventoryIconColor { get; set; } = Microsoft.Xna.Framework.Color.White;
        public Microsoft.Xna.Framework.Color GetSpriteColor() => SpriteColor;
        public Microsoft.Xna.Framework.Color GetInventoryIconColor() => InventoryIconColor;
        public static System.Collections.Generic.List<Item> ItemList { get; } = new();

        public T? GetComponent<T>() where T : class
        {
            if (typeof(T) == typeof(ItemContainer)) { ContainerLookupCount++; }
            return Component as T ?? ContainerComponent as T ?? PickableComponent as T ?? HoldableComponent as T
                ?? FabricatorComponent as T;
        }

        public bool CanClientAccess(Client client) => client.Character?.CanInteractWith(this) ?? false;

        public bool IsInteractable(Character character) => character.InteractableItems.Contains(this);

        public void CreateServerEvent<T>(T ic, ItemComponent.IEventData data)
            where T : ItemComponent, IServerSerializable
        {
            if (ic is ConditionStorage storage)
            {
                storage.SyncEventCount++;
                storage.LastEventData = data;
            }
        }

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
        public const int ContainedIndicatorHeight = 10;
        public int NetworkEventCount { get; private set; }
        public bool RejectPut { get; set; }
        public System.Collections.Generic.IEnumerable<Item> AllItemsMod => Items;
        public VisualSlot[]? visualSlots { get; set; }
        public bool IsEmpty() => Items.Count == 0;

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

            // 与原版一致：槽位里已有物品时只接受同原型、同品质、同磨损状态且没超堆叠上限的物品
            if (Items.Count == 0) { return true; }
            if (item.Condition >= 100.0f)
            {
                if (Items.Any(it => it.Condition < 100.0f)) { return false; }
            }
            else if (Math.Abs(item.Condition) < 0.01f)
            {
                if (Items.Any(it => Math.Abs(it.Condition) >= 0.01f)) { return false; }
            }
            else
            {
                return false;
            }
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
        public ItemInventory Inventory { get; set; } = new();
        public Microsoft.Xna.Framework.Graphics.Sprite? InventoryTopSprite { get; set; }
        public Microsoft.Xna.Framework.Graphics.Sprite? InventoryBottomSprite { get; set; }
        public bool ShowContainedStateIndicator { get; set; }
        public GUIComponent? GuiFrame { get; set; }
        public int GetMaxStackSize(int slotIndex) => 8;
    }

    public sealed class Character
    {
        public static Character? Controlled { get; set; }

        public HashSet<Inventory> AccessibleInventories { get; } = new();
        public HashSet<Item> InteractableItems { get; } = new();
        public CharacterInventory? Inventory { get; set; }

        public bool CanAccessInventory(Inventory inventory, CharacterInventory.AccessLevel accessLevel)
            => AccessibleInventories.Contains(inventory);

        public bool CanInteractWith(Item item) => InteractableItems.Contains(item);
    }

    public class CharacterInventory
    {
        public enum AccessLevel
        {
            AllowBotsAndPets
        }

        public Item? LeftHandItem { get; set; }
        public Item? RightHandItem { get; set; }

        public Item? GetItemInLimbSlot(InvSlotType slot)
            => slot == InvSlotType.LeftHand ? LeftHandItem : slot == InvSlotType.RightHand ? RightHandItem : null;
    }

    public sealed class NetworkMember
    {
        public bool IsClient { get; init; }
        public bool IsServer { get; init; }
    }

    public static class GameMain
    {
        public static NetworkMember? NetworkMember { get; set; }
        public static int GraphicsHeight { get; set; } = 1080;
    }
}

namespace Barotrauma.Networking
{
    public interface IReadMessage
    {
        byte ReadByte();

        int ReadRangedInteger(int min, int max);

        ushort ReadUInt16();

        Identifier ReadIdentifier();

        float ReadSingle();
    }

    public interface IWriteMessage
    {
        void WriteRangedInteger(int value, int min, int max);

        void WriteIdentifier(Identifier identifier);

        void WriteSingle(float value);
    }

    public static class NetEntityEvent
    {
        public interface IData;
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

        public Identifier ReadIdentifier() => Identifier.Empty;

        public float ReadSingle() => 0.0f;
    }

    public sealed class EventMessage : IReadMessage
    {
        private readonly Queue<(byte Kind, int IntValue, float FloatValue, Identifier IdentifierValue)> tokens = new();

        public EventMessage Add(byte value) { tokens.Enqueue((0, value, 0, Identifier.Empty)); return this; }
        public EventMessage AddRanged(int value) { tokens.Enqueue((1, value, 0, Identifier.Empty)); return this; }
        public EventMessage AddIdentifier(Identifier value) { tokens.Enqueue((2, 0, 0, value)); return this; }
        public EventMessage AddSingle(float value) { tokens.Enqueue((3, 0, value, Identifier.Empty)); return this; }

        private (byte Kind, int IntValue, float FloatValue, Identifier IdentifierValue) Next(byte expected)
        {
            var token = tokens.Dequeue();
            if (token.Kind != expected) { throw new Exception($"EventMessage: expected token kind {expected}, got {token.Kind}."); }
            return token;
        }

        public byte ReadByte() => (byte)Next(0).IntValue;

        public int ReadRangedInteger(int min, int max) => Next(1).IntValue;

        public ushort ReadUInt16() => (ushort)Next(1).IntValue;

        public Identifier ReadIdentifier() => Next(2).IdentifierValue;

        public float ReadSingle() => Next(3).FloatValue;
    }

    public sealed class EventWriter : IWriteMessage
    {
        public int Count { get; private set; }
        public Identifier Identifier { get; private set; } = Identifier.Empty;
        public int RangedMin { get; private set; }
        public int RangedMax { get; private set; }
        public float Single { get; private set; }
        public List<(int Value, int Min, int Max)> RangedValues { get; } = new();

        public void WriteRangedInteger(int value, int min, int max)
        {
            if (value < min || value > max) { throw new ArgumentOutOfRangeException(nameof(value), $"Value {value} out of range {min}..{max}."); }
            Count = value;
            RangedMin = min;
            RangedMax = max;
            RangedValues.Add((value, min, max));
        }

        public void WriteIdentifier(Identifier identifier) => Identifier = identifier;

        public void WriteSingle(float value) => Single = value;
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
        public interface IEventData : Barotrauma.Networking.NetEntityEvent.IData;

        protected ItemComponent(Item item, ContentXElement element)
        {
            Item = item;
        }

        public Item Item { get; }
        public bool IsActive { get; set; }
        public bool UpdateWhenBroken { get; set; }

        public virtual void Update(float deltaTime, Camera cam) { }

        public virtual IEventData ServerGetEventData() => null!;

        public virtual bool ValidateEventData(Barotrauma.Networking.NetEntityEvent.IData data) => true;

        protected T ExtractEventData<T>(Barotrauma.Networking.NetEntityEvent.IData? data) where T : IEventData
            => TryExtractEventData<T>(data, out T componentData)
                ? componentData
                : throw new Exception($"Malformed event data for {typeof(T).Name}");

        protected bool TryExtractEventData<T>(Barotrauma.Networking.NetEntityEvent.IData? data, out T componentData)
            where T : IEventData
        {
            if (data is T value)
            {
                componentData = value;
                return true;
            }
            componentData = default!;
            return false;
        }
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
        public static System.Reflection.MethodInfo Method(Type type, string name, Type[]? parameters = null) => null!;

        public static System.Reflection.FieldInfo? Field(Type type, string name)
            => type.GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static
                | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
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
    using Barotrauma.Items.Components;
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
        public int SyncEventCount { get; internal set; }

        public ItemComponent.IEventData? LastEventData { get; internal set; }

        public void TestPut(Item item) => OnItemPut(item);
    }
}
