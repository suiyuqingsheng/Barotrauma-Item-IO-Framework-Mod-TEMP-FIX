using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace ItemIOFramework;

/// <summary>
/// 让制造机的输入提示也能认出任意槽位上的物品箱。
/// </summary>
/// <remarks>
/// 原版按链接库存的槽位索引去读箱子库存（<c>GetItemAt(i)</c>），箱子不在第 0 槽时永远读不到内容。
/// 这里沿用原版的高亮节拍补一次检查；每帧重新触发高亮会把淡入动画反复重置，反而什么都看不见。
/// </remarks>
internal static class FabricatorPatches
{
    [HarmonyPatch]
    internal static class DrawInputOverLayPatch
    {
        private static readonly FieldInfo? missingIngredientCountsField =
            AccessTools.Field(typeof(Fabricator), "missingIngredientCounts");

        private static readonly FieldInfo? linkedInventoriesField =
            AccessTools.Field(typeof(Fabricator), "linkedInventories");

        private static readonly FieldInfo? highlightTimerField =
            AccessTools.Field(typeof(Fabricator), "ingredientHighlightTimer");

        private static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(Fabricator), "DrawInputOverLay");

        /// <summary>记下原版本帧是否会执行高亮，补丁必须和它同频。</summary>
        public static void Prefix(Fabricator __instance, out bool __state)
        {
            __state = highlightTimerField?.GetValue(__instance) is float timer && timer <= 0.0f;
        }

        public static void Postfix(Fabricator __instance, bool __state)
        {
            if (!__state) { return; }

            if (missingIngredientCountsField?.GetValue(__instance) is not Dictionary<FabricationRecipe.RequiredItem, int> missingCounts ||
                missingCounts.Count == 0)
            {
                return;
            }

            if (linkedInventoriesField?.GetValue(__instance) is not HashSet<Inventory> linkedInventories) { return; }

            foreach (Inventory inventory in linkedInventories)
            {
                VisualSlot[]? visualSlots = inventory.visualSlots;
                if (visualSlots == null) { continue; }

                for (int i = 0; i < inventory.Capacity; i++)
                {
                    VisualSlot visualSlot = visualSlots[i];
                    // 原版已经高亮过的槽位不重复处理
                    if (visualSlot.HighlightTimer > 0.0f) { continue; }

                    if (!ContainsMissingIngredient(inventory, i, missingCounts)) { continue; }

                    visualSlot.ShowBorderHighlight(GUIStyle.Green, 0.5f, 0.5f, 0.2f);
                }
            }
        }

        /// <summary>槽位里是否有箱子的堆叠物品能补上缺失的材料。</summary>
        private static bool ContainsMissingIngredient(Inventory inventory, int slotIndex,
            Dictionary<FabricationRecipe.RequiredItem, int> missingCounts)
        {
            foreach (Item item in inventory.GetItemsAt(slotIndex))
            {
                if (item.OwnInventory == null) { continue; }

                ConditionStorage? storage = ConditionStorage.GetFromInventory(item.OwnInventory);
                if (storage?.GetStackedItem() is not { } stackedItem) { continue; }

                if (missingCounts.Keys.Any(requiredItem => requiredItem.MatchesItem(stackedItem))) { return true; }
            }
            return false;
        }
    }
}
