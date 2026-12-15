using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace ItemIOFramework;

/// <summary>
/// 容器界面上的入箱操作：合并堆叠时先把散装物品并入箱子，以及把持有容器里的物品推进箱子的按钮。
/// </summary>
/// <remarks>
/// 被补丁的两个方法都只存在于客户端程序集，所以这些补丁不能放进共享项目。
/// </remarks>
internal static class ItemContainerPatches
{
    private static readonly Identifier pushAllTextKey = "stackbox.pushall".ToIdentifier();

    /// <summary>
    /// 点"合并堆叠"时，先把其它槽位的散装物品并入本容器里的箱子。
    /// </summary>
    /// <remarks>
    /// 原版的合并只看槽位之间的堆叠，箱子里的物品对它来说是空的；
    /// 先入箱才能让散装物品和箱子里的堆叠合并到一起。
    /// <br/><br/>
    /// 这里可以直接本地移动：原版合并结束时会给容器发库存声明，
    /// 服务端对来源库存的认知会跟着更新，不存在陈旧状态把物品加回来的问题。
    /// </remarks>
    [HarmonyPatch]
    internal static class MergeStacksPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(ItemContainer), "MergeStacks");

        public static void Prefix(ItemContainer __instance)
        {
            ItemInventory inventory = __instance.Inventory;
            List<ConditionStorage> boxes = ConditionStoragePush.CollectBoxes(inventory);
            if (boxes.Count == 0) { return; }

            for (int i = 0; i < inventory.Capacity; i++)
            {
                // 入箱会把物品从槽位里移走，遍历之前先复制一份
                foreach (Item item in inventory.GetItemsAt(i).ToList())
                {
                    ConditionStoragePush.TryPushIntoAny(item, boxes, Character.Controlled);
                }
            }
        }
    }

    /// <summary>
    /// 在容量大于 1 的容器界面上追加"全部转入物品箱"按钮。
    /// </summary>
    /// <remarks>
    /// 按钮区是界面里唯一的布局组，原版在创建界面时就已经算好了标题宽度，
    /// 追加的按钮只会挤在已有按钮的左边。
    /// </remarks>
    [HarmonyPatch]
    internal static class CreateGUIPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(ItemContainer), "CreateGUI");

        public static void Postfix(ItemContainer __instance)
        {
            if (__instance.Inventory.Capacity <= 1) { return; }

            GUIComponent? buttonArea = __instance.GuiFrame?.FindChild(static c => c is GUILayoutGroup, recursive: true);
            if (buttonArea == null) { return; }

            new GUIButton(new RectTransform(Vector2.One, buttonArea.RectTransform, scaleBasis: ScaleBasis.Smallest),
                style: "MergeStacksButton")
            {
                ToolTip = TextManager.Get(pushAllTextKey),
                OnClicked = (btn, userdata) =>
                {
                    TransferHeldItemsToBoxes(__instance);
                    return true;
                }
            };
        }
    }

    /// <summary>
    /// 把左右手持有容器里的物品交给目标容器内的箱子。
    /// </summary>
    /// <remarks>
    /// 联网客户端只发批量放入请求，不做本地移动：这条路径不会给来源库存发任何声明，
    /// 本地移动会让服务端对来源库存的陈旧状态把物品加回去，而客户端数量不会回退。
    /// </remarks>
    private static void TransferHeldItemsToBoxes(ItemContainer target)
    {
        Character? character = Character.Controlled;
        if (character == null) { return; }

        // 只转入已装物品的箱子，空箱不参与候选
        List<ConditionStorage> boxes = ConditionStoragePush.CollectBoxes(target.Inventory);
        if (boxes.Count == 0) { return; }

        ItemInventory? leftHand = GetHandInventory(character, InvSlotType.LeftHand);
        ItemInventory? rightHand = GetHandInventory(character, InvSlotType.RightHand);

        TransferHeldItems(leftHand, boxes, character);
        // 双手持握的物品同时占据左右手槽位，同一个库存只能处理一次
        if (rightHand != null && !ReferenceEquals(rightHand, leftHand))
        {
            TransferHeldItems(rightHand, boxes, character);
        }

        // 只排队不放入时没有东西会激活箱子组件，队列必须在这里立刻发出去
        foreach (ConditionStorage box in boxes) { box.FlushRequests(); }
    }

    private static ItemInventory? GetHandInventory(Character character, InvSlotType handSlot) =>
        character.Inventory?.GetItemInLimbSlot(handSlot)?.OwnInventory;

    private static void TransferHeldItems(ItemInventory? handInventory, List<ConditionStorage> boxes, Character character)
    {
        if (handInventory == null) { return; }

        // 直接移动会把物品从手持容器里移走，遍历前先复制一份
        foreach (Item item in handInventory.AllItemsMod.ToList())
        {
            ConditionStoragePush.TryTransferIntoAny(item, boxes, character);
        }
    }
}
