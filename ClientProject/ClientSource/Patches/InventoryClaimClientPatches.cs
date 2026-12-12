using Barotrauma;
using HarmonyLib;
using System;
using System.Reflection;

namespace ItemIOFramework;

/// <summary>
/// 客户端不再为带 <see cref="ConditionStorage"/> 的箱子发送原版库存声明。
/// </summary>
/// <remarks>
/// 箱子的放入与取出都已经走本模组的自定义协议。服务端会拒收箱子的库存声明并回发校正事件，
/// 这条往返对两端都是纯浪费；箱子库存的权威状态由服务端的库存事件和数量事件决定。
/// <br/><br/>
/// 只拦 <see cref="ItemInventory"/> 的分片事件方法，所以 <c>syncItemsDelay</c> 仍然会在
/// <c>Inventory.CreateNetworkEvent()</c> 里设置，角色库存和其他容器的声明也照常发送。
/// </remarks>
internal static class InventoryClaimClientPatches
{
    [HarmonyPatch]
    internal static class ItemInventoryCreateNetworkEventPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(ItemInventory), "CreateNetworkEvent", [typeof(Range)]);

        /// <summary>箱子的库存声明不创建事件；服务端和单机不受影响。</summary>
        public static bool Prefix(ItemInventory __instance)
        {
            if (GameMain.NetworkMember is not { IsClient: true }) { return true; }
            return ConditionStorage.GetFromInventory(__instance) == null;
        }
    }
}
