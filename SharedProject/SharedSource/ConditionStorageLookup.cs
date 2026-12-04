using Barotrauma;
using System.Runtime.CompilerServices;

namespace ItemIOFramework;

/// <summary>
/// 按物品缓存存储组件的查找结果，避免每次库存变动都重新遍历组件列表。
/// </summary>
/// <remarks>
/// 物品的组件列表在创建之后就不会再变化，所以查找结果可以一直缓存到物品销毁。
/// 弱引用表保证缓存不会延长物品的生命周期；"没有存储组件"也用哨兵对象记下来，
/// 这样没有该组件的物品同样只需要查一次。库存写入、移除、交换与丢弃都会走到这里，
/// 缓存命中时只剩一次弱表查询。
/// </remarks>
internal static class ConditionStorageLookup
{
    // 表示"该物品没有存储组件"的哨兵值
    private static readonly object noStorage = new();

    private static readonly ConditionalWeakTable<Item, object> storageByItem = [];

    public static ConditionStorage? GetFromInventory(Inventory inventory)
    {
        if (inventory.Owner is not Item parentItem) { return null; }

        if (storageByItem.TryGetValue(parentItem, out object? cached))
        {
            return cached as ConditionStorage;
        }

        ConditionStorage? storage = parentItem.GetComponent<ConditionStorage>();
        storageByItem.AddOrUpdate(parentItem, storage is null ? noStorage : storage);
        return storage;
    }

    public static void Clear() => storageByItem.Clear();
}
