using Barotrauma;
using System.Runtime.CompilerServices;

namespace ItemIOFramework;

/// <summary>
/// 一次放入操作的压缩计划。
/// </summary>
/// <param name="AbsorbCount">需要转入计数部分的实体数量。</param>
/// <param name="NewCount">压缩后的计数数量。</param>
internal readonly record struct StorePlan(int AbsorbCount, int NewCount);

/// <summary>
/// 一次取出操作的补偿计划。
/// </summary>
/// <param name="SpawnCount">本次需要生成的代表物品数量，当前最多为一个。</param>
/// <param name="NewCount">补偿后的计数数量。</param>
internal readonly record struct TakePlan(int SpawnCount, int NewCount);

/// <summary>
/// 不依赖游戏库存实例的数量规划与状态不变量计算。
/// </summary>
internal static class ConditionStorageState
{
    /// <summary>
    /// 计算包含槽位代表物品在内的实际总量。
    /// </summary>
    public static int GetTotalCount(int stackedCount, int slotCount) => stackedCount + slotCount;

    /// <summary>
    /// 计算放入后应压缩的实体数量，并受剩余容量限制。
    /// </summary>
    public static StorePlan PlanStore(int currentCount, int maxCount, int slotCount, int preserveCount)
    {
        int excess = Math.Max(0, slotCount - preserveCount);
        int available = Math.Max(0, maxCount - currentCount);
        int absorbCount = Math.Min(excess, available);
        return new StorePlan(absorbCount, currentCount + absorbCount);
    }

    /// <summary>
    /// 计算一次移除后是否需要补回一个代表物品。
    /// </summary>
    public static TakePlan PlanTake(int currentCount, int slotCount, int preserveCount)
    {
        int missing = Math.Max(0, preserveCount - slotCount);
        int spawnCount = missing > 0 && currentCount > 0 ? 1 : 0;
        return new TakePlan(spawnCount, currentCount - spawnCount);
    }
}

/// <summary>
/// 记录服务端已经压缩并进入删除队列的物品，防止旧库存事件把它们重新放回库存。
/// </summary>
/// <remarks>
/// 使用弱引用表避免长期持有已销毁物品；只有服务端库存写入路径会读取这些标记。
/// </remarks>
internal static class ConditionStorageAbsorbedItems
{
    private static readonly ConditionalWeakTable<Item, object> absorbedItems = [];

    /// <summary>
    /// 标记物品已被服务端压缩。
    /// </summary>
    public static void Mark(Item item) => absorbedItems.AddOrUpdate(item, new object());

    /// <summary>
    /// 判断物品是否已被服务端压缩。
    /// </summary>
    public static bool Contains(Item item) => absorbedItems.TryGetValue(item, out _);

    /// <summary>
    /// 判断当前平台是否允许把物品写入库存；客户端校正状态不受影响。
    /// </summary>
    public static bool CanPutOnServer(Item item) =>
        GameMain.NetworkMember is not { IsServer: true } || !Contains(item);

    /// <summary>
    /// 清空所有标记；插件卸载时调用，避免静态表继续持有物品。
    /// </summary>
    public static void Clear() => absorbedItems.Clear();
}
