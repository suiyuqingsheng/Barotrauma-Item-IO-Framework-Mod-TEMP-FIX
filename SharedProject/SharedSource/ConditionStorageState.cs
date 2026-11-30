using Barotrauma;
using System.Runtime.CompilerServices;

namespace ItemIOFramework;

internal readonly record struct StorePlan(int AbsorbCount, int NewCount);
internal readonly record struct TakePlan(int SpawnCount, int NewCount);

internal static class ConditionStorageState
{
    public static int GetTotalCount(int stackedCount, int slotCount) => stackedCount + slotCount;
    public static StorePlan PlanStore(int currentCount, int maxCount, int slotCount, int preserveCount)
    {
        int excess = Math.Max(0, slotCount - preserveCount);
        int available = Math.Max(0, maxCount - currentCount);
        int absorbCount = Math.Min(excess, available);
        return new StorePlan(absorbCount, currentCount + absorbCount);
    }

    public static TakePlan PlanTake(int currentCount, int slotCount, int preserveCount)
    {
        int missing = Math.Max(0, preserveCount - slotCount);
        int spawnCount = missing > 0 && currentCount > 0 ? 1 : 0;
        return new TakePlan(spawnCount, currentCount - spawnCount);
    }
}

internal static class ConditionStorageAbsorbedItems
{
    private static readonly ConditionalWeakTable<Item, object> absorbedItems = new();

    public static void Mark(Item item) => absorbedItems.AddOrUpdate(item, new object());

    public static bool Contains(Item item) => absorbedItems.TryGetValue(item, out _);

    public static bool CanPutOnServer(Item item) =>
        GameMain.NetworkMember is not { IsServer: true } || !Contains(item);
}
