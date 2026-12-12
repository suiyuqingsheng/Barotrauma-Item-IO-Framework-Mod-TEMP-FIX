using Barotrauma;
using Barotrauma.Networking;
using HarmonyLib;
using System.Collections.Generic;
using System.Reflection;

namespace ItemIOFramework;

/// <summary>
/// 针对原版库存声明读取的补丁；只存在于服务端项目。
/// </summary>
/// <remarks>
/// 与 <see cref="InventoryPatches"/> 分开是因为被补丁的方法只存在于服务端程序集，
/// 放进共享项目会让客户端在打补丁时找不到目标方法。
/// </remarks>
internal static class InventoryClaimPatches
{
    /// <summary>
    /// 让服务端拒绝客户端对存储库存的库存声明。
    /// </summary>
    /// <remarks>
    /// 原版会把客户端声明里缺失的物品当成"被客户端取走"并全部丢弃。
    /// 失步的客户端（例如中途加入时没收到代表物品）会把整格代表物品声明成已取走，
    /// 服务端随后逐个丢弃它们，数量和物品一起丢失。
    /// <br/><br/>
    /// 放入与取出都改由本模组的自定义协议处理，这里只回发权威状态让客户端校正。
    /// </remarks>
    [HarmonyPatch]
    internal static class ServerEventReadPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Inventory), "ServerEventRead",
                [typeof(IReadMessage), typeof(Client)]);

        public static bool Prefix(Inventory __instance, IReadMessage msg, Client sender)
        {
            ConditionStorage? storage = ConditionStorage.GetFromInventory(__instance);
            if (storage == null) { return true; }

            // 必须把这条库存声明读完，否则同一条物品事件里后续的读取会错位。
            // 原版会把一条声明按每条消息 128 个物品拆开，所以沿用原版的就绪判断：
            // 所有槽位的 ID 到齐之前不比较也不校正，到齐后只比较一次。
            List<ushort>[] claimedItemIds = storage.GetClaimBuffer(sender, __instance.Capacity);
            __instance.SharedRead(msg, claimedItemIds, out bool readyToApply);
            if (!readyToApply) { return false; }

            // 声明与权威状态一致时不需要校正。每次正常的放入或取出都会带来一条声明，
            // 无条件回发两条事件会把服务端事件队列堆到告警线以上。
            bool matches = MatchesAuthoritativeState(__instance, claimedItemIds);
            storage.ReleaseClaimBuffer(sender);
            if (matches) { return false; }

            // 失步的客户端可能停在任何数量上，数量没变也要强制重发权威值，
            // 否则它会一直错到下一次真实数量变化才被纠正。
            storage.SyncItemCount(force: true);
            __instance.CreateNetworkEvent();
            return false;
        }

        /// <summary>声明必须与权威库存完全一致：每个槽位里的物品 ID 集合相同。</summary>
        private static bool MatchesAuthoritativeState(Inventory inventory, List<ushort>[] claimedItemIds)
        {
            for (int slotIndex = 0; slotIndex < inventory.Capacity; slotIndex++)
            {
                List<ushort>? claimed = claimedItemIds[slotIndex];
                if (claimed == null) { return false; }

                int authoritativeCount = 0;
                foreach (Item item in inventory.GetItemsAt(slotIndex))
                {
                    authoritativeCount++;
                    if (!claimed.Contains(item.ID)) { return false; }
                }
                if (authoritativeCount != claimed.Count) { return false; }
            }
            return true;
        }
    }
}
