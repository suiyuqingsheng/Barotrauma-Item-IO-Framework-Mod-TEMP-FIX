using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Reflection;

namespace ItemIOFramework;

/// <summary>
/// 在使用 <see cref="ConditionStorage"/> 的物品的背包槽位上绘制堆叠指示器，
/// 并在物品的提示框里显示堆叠的数量。
/// </summary>
/// <remarks>
/// 游戏提供了一个钩子，会在绘制背包槽位时、物品本身画好之后被调用。
/// 用这个钩子代替给 <see cref="Inventory.DrawSlot"/> 打补丁，可以避免游戏更新该方法后插件失效。
/// </remarks>
internal static class InventorySlotHooks
{
    // 原版的指示器绘制方法是私有的，只能通过反射调用；委托只在加载时创建一次
    private static readonly Action<SpriteBatch, Inventory, Sprite, Sprite, Rectangle, float, bool>? vanillaDrawItemStateIndicator =
        CreateDrawItemStateIndicatorDelegate();

    // 样式对象在内容重新加载后会被替换，靠比较引用就能知道缓存是否还有效
    private static GUIComponentStyle? cachedIndicatorStyle;

    private static Sprite? cachedIndicatorSprite;
    private static Sprite? cachedEmptyIndicatorSprite;

    private static readonly Identifier stackedCountTextKey = "stackbox.stackedcount".ToIdentifier();

    /// <remarks>
    /// 这些静态字段存放的是游戏对象，主动清空可以避免插件侧静态引用延长它们的生命周期。
    /// </remarks>
    internal static void ResetCaches()
    {
        cachedIndicatorStyle = null;
        cachedIndicatorSprite = null;
        cachedEmptyIndicatorSprite = null;
    }

    private static Action<SpriteBatch, Inventory, Sprite, Sprite, Rectangle, float, bool>? CreateDrawItemStateIndicatorDelegate()
    {
        MethodInfo? method = AccessTools.Method(typeof(Inventory), "DrawItemStateIndicator",
            new[] { typeof(SpriteBatch), typeof(Inventory), typeof(Sprite), typeof(Sprite), typeof(Rectangle), typeof(float), typeof(bool) });
        if (method == null) { return null; }

        try
        {
            return (Action<SpriteBatch, Inventory, Sprite, Sprite, Rectangle, float, bool>)
                method.CreateDelegate(typeof(Action<SpriteBatch, Inventory, Sprite, Sprite, Rectangle, float, bool>));
        }
        catch (Exception)
        {
            // 绑定失败时委托为空，指示器不会被绘制
            return null;
        }
    }

    /// <remarks>
    /// GetDefaultSprite/GetSprite 每次调用都要做字典查找和一次 LINQ 取首项，
    /// 而这里每个槽位每帧都要取两个贴图，所以按样式对象缓存结果。
    /// </remarks>
    private static void GetIndicatorSprites(out Sprite? indicatorSprite, out Sprite? emptyIndicatorSprite)
    {
        GUIComponentStyle? indicatorStyle = GUIStyle.GetComponentStyle("ContainedStateIndicator.Default");
        if (!ReferenceEquals(indicatorStyle, cachedIndicatorStyle))
        {
            cachedIndicatorStyle = indicatorStyle;
            cachedIndicatorSprite = indicatorStyle?.GetDefaultSprite();
            cachedEmptyIndicatorSprite = indicatorStyle?.GetSprite(GUIComponent.ComponentState.Hover);
        }

        indicatorSprite = cachedIndicatorSprite;
        emptyIndicatorSprite = cachedEmptyIndicatorSprite;
    }

    private static Sprite? GetTargetSprite(ConditionStorage storage)
    {
        Item? stackedItem = storage.GetStackedItem();
        if (stackedItem == null) { return null; }

        return stackedItem.Prefab.InventoryIcon ?? stackedItem.Sprite;
    }

    internal static void OnDrawSlotForeground(SpriteBatch spriteBatch, Inventory inventory, VisualSlot slot,
        Item item, int slotIndex, bool drawItem, InvSlotType type)
    {
        if (inventory == null || item == null) { return; }

        ConditionStorage? storage = item.GetComponent<ConditionStorage>();
        if (storage == null || (!storage.showIcon && !storage.showCount))
        {
            return;
        }

        Rectangle rect = slot.Rect;
        rect.Location += slot.DrawOffset.ToPoint();

        if (slot.HighlightColor.A > 0)
        {
            float inflateAmount = slot.HighlightColor.A / 255.0f * slot.HighlightScaleUpAmount * 0.5f;
            rect.Inflate(rect.Width * inflateAmount, rect.Height * inflateAmount);
        }

        Rectangle conditionIndicatorArea = default;

        // 数量的校验要先于图标绘制：容器缺失或自带背景图时，图标同样不绘制
        if (storage.showCount && !TryGetConditionIndicatorArea(storage, item, slot, rect, out conditionIndicatorArea))
        {
            return;
        }

        if (storage.showIcon)
        {
            DrawStackedItemIcon(spriteBatch, slot, item, storage, rect);
        }

        if (storage.showCount)
        {
            DrawStackedCount(spriteBatch, inventory, storage, conditionIndicatorArea);
        }
    }

    internal static void OnItemSlotGetTooltip(ref LocalizedString tooltip, Item item, IEnumerable<Item> itemsInSlot, Character character)
    {
        if (item == null) { return; }

        ConditionStorage? storage = item.GetComponent<ConditionStorage>();
        if (storage == null) { return; }

        LocalizedString countText = TextManager.GetFormatted(stackedCountTextKey,
            storage.currentItemCount, storage.maxItemCount);

        tooltip += "\n" + countText;
    }

    /// <summary>
    /// 计算数量指示器的绘制区域。
    /// </summary>
    /// <returns>物品没有容器组件，或者容器自带背景图而不适合叠加指示器时返回 false。</returns>
    private static bool TryGetConditionIndicatorArea(ConditionStorage storage, Item item, VisualSlot slot, Rectangle rect,
        out Rectangle conditionIndicatorArea)
    {
        conditionIndicatorArea = default;

        // 直接用存储组件缓存好的 ItemContainer，避免每帧再做一次组件查找
        ItemContainer? itemContainer = storage.itemContainer;
        if (itemContainer == null)
        {
            // 槽位每帧都会重画，所以每个组件只报告一次错误
            if (!storage.missingContainerReported)
            {
                storage.missingContainerReported = true;
                Plugin.DebugConsole.ThrowError($"Item {item.Prefab.Identifier} has ConditionStorage but no ItemContainer!");
            }
            return false;
        }

        if (itemContainer.InventoryTopSprite != null || itemContainer.InventoryBottomSprite != null)
        {
            return false;
        }

        if (itemContainer.ShowContainedStateIndicator)
        {
            conditionIndicatorArea = new Rectangle(rect.X, rect.Bottom - (int)(10 * GUI.Scale), rect.Width, (int)(10 * GUI.Scale));
            return true;
        }

        int subInventoryDir = slot.SubInventoryDir;
        conditionIndicatorArea = new Rectangle(
            rect.X, subInventoryDir < 0 ? rect.Bottom + HUDLayoutSettings.Padding / 2 : rect.Y - HUDLayoutSettings.Padding / 2 - Inventory.ContainedIndicatorHeight,
            rect.Width, Inventory.ContainedIndicatorHeight);
        conditionIndicatorArea.Inflate(-4, 0);
        return true;
    }

    /// <summary>在数量指示器上绘制进度和"当前数量/上限"文字。</summary>
    private static void DrawStackedCount(SpriteBatch spriteBatch, Inventory inventory, ConditionStorage storage,
        Rectangle conditionIndicatorArea)
    {
        GetIndicatorSprites(out Sprite? indicatorSprite, out Sprite? emptyIndicatorSprite);
        if (indicatorSprite == null || emptyIndicatorSprite == null) { return; }

        float state = storage.maxItemCount > 0
            ? storage.currentItemCount / (float)storage.maxItemCount
            : 0.0f;
        // 和原版一样的状态指示器，只是里面表示的是堆叠数量而不是容器内物品的磨损度
        vanillaDrawItemStateIndicator?.Invoke(spriteBatch, inventory, indicatorSprite, emptyIndicatorSprite, conditionIndicatorArea, state, false);

        string countText = storage.GetCountText(GUIStyle.SmallFont.Value, out Vector2 textSize);
        const float textScale = 0.75f;
        textSize *= textScale;
        GUIStyle.SmallFont.DrawString(spriteBatch, countText,
            conditionIndicatorArea.Center.ToVector2() - (textSize * 0.5f),
            Color.White, 0.0f, Vector2.Zero, textScale, SpriteEffects.None, 0.0f);
    }

    private static void DrawStackedItemIcon(SpriteBatch spriteBatch, VisualSlot slot, Item item,
        ConditionStorage storage, Rectangle rect)
    {
        Sprite? itemSprite = GetTargetSprite(storage);
        if (itemSprite == null) { return; }

        float scale = Math.Min(Math.Min((rect.Width - 10) / itemSprite.size.X, (rect.Height - 10) / itemSprite.size.Y), 2.0f);

        float rotation = 0.0f;
        if (slot.HighlightColor.A > 0)
        {
            rotation = (float)Math.Sin(slot.HighlightTimer * MathHelper.TwoPi) * slot.HighlightTimer * 0.3f;
        }

        Color spriteColor = itemSprite == item.Sprite ? item.GetSpriteColor() : item.GetInventoryIconColor();

        Vector2 center = rect.Center.ToVector2()
            + new Vector2(storage.iconShiftX, storage.iconShiftY) * slot.Rect.Size.ToVector2() * 0.5f;

        // 槽位位于屏幕底部时，原版会把物品贴图往上移，
        // 堆叠物品的图标也要跟着移动才能保持对齐
        if (center.Y > GameMain.GraphicsHeight)
        {
            center.Y -= Math.Min(
                center.Y + itemSprite.size.Y / 2 * scale - GameMain.GraphicsHeight,
                center.Y - itemSprite.size.Y / 2 * scale - rect.Y);
        }

        itemSprite.Draw(spriteBatch, center, spriteColor, rotation, scale * storage.iconScale);
    }
}
