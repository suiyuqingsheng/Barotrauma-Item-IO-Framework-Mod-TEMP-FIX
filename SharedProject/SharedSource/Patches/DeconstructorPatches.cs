using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using System.Collections.Generic;
using System.Reflection;

namespace ItemIOFramework;

/// <summary>
/// 让分解机的产物优先进入链接容器里的物品箱。
/// </summary>
/// <remarks>
/// 原版已经把输出容器里的产物推进链接的容器，这里只在它之前先把产物送进箱子；
/// 箱子放不下的产物留在输出容器里，由原版继续处理。
/// <br/><br/>
/// 补丁放在共享项目而不是服务端项目：单机模式下只加载客户端程序集，
/// 而原版在单机下同样会把产物推进链接容器，箱子优先级必须在单机里也生效。
/// 联网客户端由前缀里的守卫跳过，与原版一致。
/// </remarks>
internal static class DeconstructorPatches
{
    [HarmonyPatch]
    internal static class PutItemsToLinkedContainerPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Deconstructor), "PutItemsToLinkedContainer");

        public static void Prefix(Deconstructor __instance)
        {
            if (GameMain.NetworkMember is { IsClient: true }) { return; }

            ItemContainer? outputContainer = __instance.OutputContainer;
            if (outputContainer?.Inventory == null || outputContainer.Inventory.IsEmpty()) { return; }

            // 空的物品箱也要作为候选：已装物品的箱子由 CollectBoxes 排在前面，
            // 装不下的产物再尝试空箱，与参考实现一致。
            List<ConditionStorage> boxes = [];
            foreach (MapEntity linkedTo in __instance.Item.linkedTo)
            {
                if (linkedTo is not Item linkedItem) { continue; }
                if (linkedItem.GetComponent<Fabricator>() != null) { continue; }

                ItemContainer? itemContainer = linkedItem.GetComponent<ItemContainer>();
                if (itemContainer == null) { continue; }

                boxes.AddRange(ConditionStoragePush.CollectBoxes(itemContainer.Inventory, includeEmpty: true));
            }
            if (boxes.Count == 0) { return; }

            // 输出槽里可能有其它容器，原版会优先把产物放进去；这里连同容器内的产物一起收集
            foreach (Item outputItem in ConditionStoragePush.CollectOutputItems(outputContainer.Inventory))
            {
                ConditionStoragePush.TryPushIntoAny(outputItem, boxes, user: null);
            }
        }
    }
}
