using Barotrauma;
using Barotrauma.Networking;

namespace ItemIOFramework;

/// <summary>
/// 客户端加入回合时补发存储组件的权威状态。
/// </summary>
/// <remarks>
/// 中途加入的客户端只会重放服务端按事件数据去重后的最早事件，
/// 拿到的数量可能是早已过期的快照值，也可能完全不知道堆叠物品的原型、品质和磨损度。
/// 这里对所有存储物品重新创建一次状态事件和库存事件，走正常事件流发给客户端。
/// </remarks>
internal static class ConditionStorageMidRoundSync
{
    internal static void OnClientJoinedRound(Client client)
    {
        foreach (Item item in Item.ItemList)
        {
            if (item.Removed) { continue; }

            ConditionStorage? storage = item.GetComponent<ConditionStorage>();
            if (storage == null) { continue; }

            storage.SyncItemCount(force: true);
            storage.itemInventory?.CreateNetworkEvent();
        }
    }
}
