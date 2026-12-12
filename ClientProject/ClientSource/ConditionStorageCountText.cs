using Barotrauma;
using Microsoft.Xna.Framework;

namespace ItemIOFramework;

public partial class ConditionStorage
{
    /// <summary>物品没有容器组件的错误已经报告过；槽位每帧都会重画，只需要报告一次。</summary>
    internal bool missingContainerReported = false;

    private ScalableFont? countTextFont;

    private int countTextCount = int.MinValue;

    private int countTextMaxCount;

    private string countText = string.Empty;

    private Vector2 countTextSize;

    /// <summary>返回“数量/上限”文字和它在当前字体下的测量尺寸。</summary>
    /// <remarks>
    /// 槽位每帧都会重画，而文字只在数量、上限或字体变化时才会改变，
    /// 缓存命中时直接复用文字和测量尺寸，不再重新拼接和测量。
    /// </remarks>
    internal string GetCountText(ScalableFont? font, out Vector2 textSize)
    {
        if (currentItemCount != countTextCount || maxItemCount != countTextMaxCount ||
            !ReferenceEquals(font, countTextFont))
        {
            countTextCount = currentItemCount;
            countTextMaxCount = maxItemCount;
            countTextFont = font;
            countText = $"{currentItemCount}/{maxItemCount}";
            countTextSize = font?.MeasureString(countText) ?? Vector2.Zero;
        }

        textSize = countTextSize;
        return countText;
    }
}
