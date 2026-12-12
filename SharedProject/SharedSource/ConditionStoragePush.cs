using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace ItemIOFramework;

/// <summary>
/// 把物品推进带 <see cref="ConditionStorage"/> 的箱子。
/// </summary>
/// <remarks>
/// 只推入已经装着物品的箱子：箱子的物品类型由第一次放入决定，把随机产物塞进空箱会把它锁成那种物品。
/// 推入直接写箱子自身库存的堆叠槽位，放不下的物品留在原处；
/// 数量、压缩与网络上报都走现有的库存补丁，客户端的放入会被排进批量消息，服务端按权威数量压缩。
/// </remarks>
internal static class ConditionStoragePush
{
    /// <summary>收集库存里已经装着物品的存储箱子。</summary>
    public static List<ConditionStorage> CollectFilledBoxes(Inventory inventory)
    {
        List<ConditionStorage> boxes = new();
        for (int i = 0; i < inventory.Capacity; i++)
        {
            foreach (Item item in inventory.GetItemsAt(i))
            {
                if (item.OwnInventory == null) { continue; }

                ConditionStorage? storage = ConditionStorage.GetFromInventory(item.OwnInventory);
                if (storage != null && storage.GetStackedItem() != null) { boxes.Add(storage); }
            }
        }
        return boxes;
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
