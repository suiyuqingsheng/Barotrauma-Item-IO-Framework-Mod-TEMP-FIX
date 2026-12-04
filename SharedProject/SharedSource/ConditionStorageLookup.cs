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
    /// <summary>
    /// 表示"该物品没有存储组件"的哨兵值。
    /// </summary>
    private static readonly object noStorage = new();

    /// <summary>
    /// 物品到存储组件或哨兵值的弱引用映射。
    /// </summary>
    private static readonly ConditionalWeakTable<Item, object> storageByItem = [];

    /// <summary>
    /// 从库存所有者上查找存储组件；角色库存和地面物品返回 null。
    /// </summary>
    /// <param name="inventory">任意库存实例。</param>
    /// <returns>库存所属物品的存储组件；库存不属于物品或物品没有该组件时返回 null。</returns>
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

    /// <summary>
    /// 清空所有缓存；插件卸载时调用，避免静态表继续持有物品。
    /// </summary>
    public static void Clear() => storageByItem.Clear();
}
