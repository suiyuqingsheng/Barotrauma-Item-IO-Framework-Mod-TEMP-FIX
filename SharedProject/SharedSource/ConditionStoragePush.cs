using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace ItemIOFramework;

/// <summary>
/// 把物品推进带 <see cref="ConditionStorage"/> 的箱子。
/// </summary>
/// <remarks>
/// 只推入已经装着物品的箱子：箱子的物品类型由第一次放入决定，把随机产物塞进空箱会把它锁成那种物品。
/// 需要把空箱也作为候选时显式传入 <c>includeEmpty</c>，已装物品的箱子始终排在空箱优先。
/// 推入直接写箱子自身库存的堆叠槽位，放不下的物品留在原处；
/// 数量、压缩与网络上报都走现有的库存补丁，客户端的放入会被排进批量消息，服务端按权威数量压缩。
/// </remarks>
internal static class ConditionStoragePush
{
    /// <summary>收集库存里的存储箱子；已装物品的箱子排在空箱前面。</summary>
    public static List<ConditionStorage> CollectBoxes(Inventory inventory, bool includeEmpty = false)
    {
        List<ConditionStorage> filledBoxes = [];
        List<ConditionStorage> emptyBoxes = new(includeEmpty ? 4 : 0);
        for (int i = 0; i < inventory.Capacity; i++)
        {
            foreach (Item item in inventory.GetItemsAt(i))
            {
                if (item.OwnInventory == null) { continue; }

                ConditionStorage? storage = ConditionStorage.GetFromInventory(item.OwnInventory);
                if (storage == null) { continue; }

                if (storage.GetStackedItem() != null)
                {
                    filledBoxes.Add(storage);
                }
                else if (includeEmpty && storage.itemInventory != null)
                {
                    emptyBoxes.Add(storage);
                }
            }
        }

        filledBoxes.AddRange(emptyBoxes);
        return filledBoxes;
    }

    /// <summary>
    /// 收集输出库存里的所有可推送物品，包括装在其它容器里的物品。
    /// </summary>
    /// <remarks>
    /// 分解仪输出槽里有其它容器时，原版会优先把产物放进那些容器，直接从输出库存枚举只能看到容器本身。
    /// 容器内的物品排在容器前面，优先把产物本身送进物品箱；物品箱自己的代表物品不展开。
    /// </remarks>
    public static List<Item> CollectOutputItems(Inventory inventory)
    {
        List<Item> items = [];
        HashSet<Item> visited = [];
        for (int i = 0; i < inventory.Capacity; i++)
        {
            foreach (Item item in inventory.GetItemsAt(i))
            {
                AddWithContentsFirst(item);
            }
        }
        return items;

        void AddWithContentsFirst(Item item)
        {
            if (!visited.Add(item)) { return; }

            ItemInventory? ownInventory = item.OwnInventory;
            if (ownInventory != null && ConditionStorage.GetFromInventory(ownInventory) == null)
            {
                for (int i = 0; i < ownInventory.Capacity; i++)
                {
                    foreach (Item contained in ownInventory.GetItemsAt(i))
                    {
                        AddWithContentsFirst(contained);
                    }
                }
            }

            items.Add(item);
        }
    }

    /// <summary>把物品推进任意一个箱子；物品本身也是箱子时不处理。</summary>
    public static bool TryPushIntoAny(Item item, IReadOnlyList<ConditionStorage> boxes, Character? user)
    {
        if (IsBox(item)) { return false; }

        foreach (ConditionStorage box in boxes)
        {
            if (TryPush(item, box, user)) { return true; }
        }
        return false;
    }

    /// <summary>
    /// 把物品交给箱子：联网客户端只把物品排进批量放入请求，由服务端移动；其它情况直接移动。
    /// </summary>
    /// <remarks>
    /// 联网客户端不能在本地移动物品：本地移动不会通知来源库存，服务端对来源库存的陈旧状态
    /// 会把物品加回来源，而这次移除不带本地取出标记，客户端数量不会跟着回退，
    /// 再次转移时服务端又会拒绝已经在箱子里的物品。
    /// </remarks>
    public static bool TryTransferIntoAny(Item item, IReadOnlyList<ConditionStorage> boxes, Character? user)
    {
        if (GameMain.NetworkMember is not { IsClient: true })
        {
            return TryPushIntoAny(item, boxes, user);
        }

        if (IsBox(item)) { return false; }

        foreach (ConditionStorage box in boxes)
        {
            ItemInventory? inventory = box.itemInventory;
            if (inventory == null || !inventory.CanBePutInSlot(item, box.slotIndex)) { continue; }

            box.RequestStore(item);
            return true;
        }
        return false;
    }

    /// <summary>
    /// 把物品写进箱子库存的堆叠槽位。
    /// </summary>
    /// <remarks>
    /// 客户端必须带上使用者：物品离开来源箱子时要靠它登记本地取出，否则服务端不会递减那个箱子的数量。
    /// </remarks>
    private static bool TryPush(Item item, ConditionStorage box, Character? user)
    {
        ItemInventory? inventory = box.itemInventory;
        if (inventory == null) { return false; }

        return inventory.TryPutItem(item, box.slotIndex, allowSwapping: false, allowCombine: false,
            user: user, createNetworkEvent: true);
    }

    private static bool IsBox(Item item) =>
        item.OwnInventory != null && ConditionStorage.GetFromInventory(item.OwnInventory) != null;
}
