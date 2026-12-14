using Barotrauma;
using HarmonyLib;
using System.Reflection;

namespace ItemIOFramework;

/// <summary>
/// 针对原版 <see cref="Item"/> 的补丁。
/// </summary>
internal static class ItemPatches
{
    /// <summary>
    /// 让客户端在玩家真实取走堆叠槽位里的物品时上报服务端。
    /// </summary>
    /// <remarks>
    /// 服务端不接受客户端对存储库存的库存声明，所以取出只能走自定义协议。
    /// 只有本地玩家发起的丢弃才算取出；服务端下发的库存校正调用 <see cref="Item.Drop"/> 时没有丢弃者。
    /// </remarks>
    [HarmonyPatch]
    internal static class DropPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Item), nameof(Item.Drop),
                [typeof(Character), typeof(bool), typeof(bool), typeof(bool)]);

        /// <summary>在原版丢弃之前记录取出，此时物品仍然位于堆叠槽位里。</summary>
        public static void Prefix(Item __instance, Character? dropper)
        {
            if (GameMain.NetworkMember is not { IsClient: true }) { return; }
            if (dropper == null || dropper != Character.Controlled) { return; }

            bool placingIntoStorage = InventoryPatches.PutItemPatch.IsPlacingIntoStorage(__instance);

            Inventory? inventory = __instance.ParentInventory;
            if (inventory == null) { return; }

            ConditionStorage? storage = ConditionStorage.GetFromInventory(inventory);
            if (storage == null || !storage.SlotContains(__instance)) { return; }

            storage.OnItemTaken(__instance, reportToServer: !placingIntoStorage);
        }
    }
}
