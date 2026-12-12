using System;

namespace ItemIOFramework;

/// <summary>
/// 不依赖游戏库存实例的数量规划与状态不变量计算。
/// </summary>
internal static class ConditionStorageState
{
    /// <summary>把存档或网络中的异常数量钳制到合法区间，避免位流读取范围不一致。</summary>
    public static int ClampCount(int count, int maxCount)
        => Math.Clamp(count, 0, Math.Max(0, maxCount));

    /// <summary>计算放入后应压缩的实体数量，并受剩余容量限制。</summary>
    public static int PlanStore(int currentCount, int maxCount, int slotCount, int preserveCount)
    {
        int excess = Math.Max(0, slotCount - preserveCount);
        int available = Math.Max(0, maxCount - currentCount);
        return Math.Min(excess, available);
    }

    /// <summary>计算一次移除后的计数数量；数量不变表示不需要补回代表物品。</summary>
    public static int PlanTake(int currentCount, int slotCount, int preserveCount)
    {
        int missing = Math.Max(0, preserveCount - slotCount);
        return missing > 0 && currentCount > 0 ? currentCount - 1 : currentCount;
    }
}
