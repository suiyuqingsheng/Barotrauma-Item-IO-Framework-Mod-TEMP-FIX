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
        /// <summary>
        /// 定位原版服务端读取客户端库存声明的方法。
        /// </summary>
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Inventory), "ServerEventRead",
                [typeof(IReadMessage), typeof(Client)]);

        /// <summary>
        /// 存储库存不接受客户端声明，直接回发权威状态。
        /// </summary>
        /// <param name="__instance">收到声明的库存。</param>
        /// <param name="msg">客户端发来的库存声明消息。</param>
        /// <param name="sender">发送声明的客户端。</param>
        /// <returns>库存不属于存储组件时返回 true，让原版继续处理。</returns>
        public static bool Prefix(Inventory __instance, IReadMessage msg, Client sender)
        {
            ConditionStorage? target = ConditionStorage.GetFromInventory(__instance);
            if (target == null) { return true; }

            // 必须把这条库存声明读完，否则同一条物品事件里后续的读取会错位
            List<ushort>[] claimedItemIds = new List<ushort>[__instance.Capacity];
            __instance.SharedRead(msg, claimedItemIds, out _);

            target.SyncItemCount();
            __instance.CreateNetworkEvent();
            return false;
        }
    }
}
