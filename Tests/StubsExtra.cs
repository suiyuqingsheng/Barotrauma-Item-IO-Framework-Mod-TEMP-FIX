namespace Microsoft.Xna.Framework
{
    public struct Rectangle
    {
        public int X;
        public int Y;
        public int Width;
        public int Height;

        public Rectangle(int x, int y, int width, int height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        public int Bottom => Y + Height;
        public int Right => X + Width;

        public Point Location
        {
            get => new(X, Y);
            set { X = value.X; Y = value.Y; }
        }

        public Point Size => new(Width, Height);
        public Point Center => new(X + Width / 2, Y + Height / 2);

        public void Inflate(int horizontal, int vertical)
        {
            X -= horizontal;
            Y -= vertical;
            Width += horizontal * 2;
            Height += vertical * 2;
        }

        public void Inflate(float horizontal, float vertical)
            => Inflate((int)horizontal, (int)vertical);
    }
}

namespace Microsoft.Xna.Framework.Graphics
{
    using Microsoft.Xna.Framework;

    public enum SpriteEffects
    {
        None
    }

    public sealed class SpriteBatch;

    public sealed class Sprite
    {
        public Vector2 size = new(32.0f, 32.0f);
        public Rectangle SourceRect = new(0, 0, 32, 32);

        public void Draw(SpriteBatch spriteBatch, Vector2 position, Color color, float rotate = 0.0f, float scale = 1.0f)
        {
        }
    }
}

namespace Barotrauma
{
    using Barotrauma.Items.Components;
    using Microsoft.Xna.Framework;
    using Microsoft.Xna.Framework.Graphics;

    public static class StringToIdentifierExtensions
    {
        public static Identifier ToIdentifier(this string value) => new(value);
    }

    public sealed class LocalizedString
    {
        public LocalizedString() { }

        public LocalizedString(string value)
        {
            Value = value;
        }

        public string Value { get; } = string.Empty;

        public static implicit operator LocalizedString(string value) => new(value);

        public static LocalizedString operator +(LocalizedString left, string right)
            => new(left.Value + right);

        public static LocalizedString operator +(string left, LocalizedString right)
            => new(left + right.Value);

        public static LocalizedString operator +(LocalizedString left, LocalizedString right)
            => new(left.Value + right.Value);
    }

    public static class TextManager
    {
        public static LocalizedString Get(Identifier identifier) => new(identifier.Value);

        public static LocalizedString Get(Identifier tag, string fallback) => new(tag.Value);

        public static LocalizedString GetFormatted(Identifier tag, params object[] args)
            => new(string.Join("/", args));
    }

    public sealed class GUIFont
    {
        public ScalableFont Value { get; } = new();

        public void DrawString(SpriteBatch spriteBatch, string text, Vector2 position, Color color,
            float rotation = 0.0f, Vector2 origin = default, float scale = 1.0f,
            SpriteEffects effects = SpriteEffects.None, float layerDepth = 0.0f)
        {
        }
    }

    public static class GUIStyle
    {
        public static GUIFont SmallFont { get; } = new();
        public static Color Green => Color.White;

        public static GUIComponentStyle? GetComponentStyle(string name) => null;
    }

    public sealed class GUIComponentStyle
    {
        public Sprite? GetDefaultSprite() => null;

        public Sprite? GetSprite(GUIComponent.ComponentState state) => null;
    }

    public enum ScaleBasis
    {
        Smallest
    }

    public class RectTransform
    {
        public RectTransform()
        {
        }

        public RectTransform(Vector2 relativeSize, RectTransform? parent = null, ScaleBasis scaleBasis = ScaleBasis.Smallest)
        {
        }

        public Rectangle Rect { get; set; }
    }

    public class GUIComponent
    {
        public enum ComponentState
        {
            None,
            Hover
        }

        public RectTransform RectTransform { get; set; } = new();

        public GUIComponent? FindChild(Func<GUIComponent, bool> predicate, bool recursive) => null;
    }

    public sealed class GUILayoutGroup : GUIComponent
    {
    }

    public sealed class GUIButton : GUIComponent
    {
        public GUIButton(RectTransform rectTransform, string? style = null)
        {
        }

        public LocalizedString? ToolTip { get; set; }

        public Func<GUIButton, object?, bool>? OnClicked { get; set; }
    }

    public static class GUI
    {
        public static float Scale { get; set; } = 1.0f;
    }

    public static class HUDLayoutSettings
    {
        public static int Padding { get; set; } = 4;
    }

    public class VisualSlot
    {
        public Rectangle Rect { get; set; }
        public Vector2 DrawOffset { get; set; }
        public Color HighlightColor { get; set; }
        public float HighlightScaleUpAmount { get; set; }
        public int SubInventoryDir { get; set; }
        public float HighlightTimer { get; set; }
        public bool Highlighted { get; private set; }

        public void ShowBorderHighlight(Color color, float fadeInTime = 0.0f, float fadeOutTime = 0.0f, float holdTime = 0.0f)
        {
            HighlightColor = color;
            HighlightTimer = 1.0f;
            Highlighted = true;
        }
    }
}

namespace Barotrauma.Items.Components
{
    public sealed class FabricationRecipe
    {
        public sealed class RequiredItem
        {
            public int Amount { get; set; } = 1;

            public Func<Item, bool>? Predicate { get; set; }

            public bool MatchesItem(Item item) => Predicate?.Invoke(item) ?? false;
        }
    }

    public sealed class Fabricator
    {
        private readonly Dictionary<FabricationRecipe.RequiredItem, int> missingIngredientCounts = new();
        private HashSet<Inventory> linkedInventories = new();
        private float ingredientHighlightTimer;

        public Dictionary<FabricationRecipe.RequiredItem, int> TestMissingCounts => missingIngredientCounts;
        public HashSet<Inventory> TestLinkedInventories => linkedInventories;

        public float TestHighlightTimer
        {
            get => ingredientHighlightTimer;
            set => ingredientHighlightTimer = value;
        }
    }

    public sealed class Deconstructor : ItemComponent
    {
        public Deconstructor(Item item) : base(item, new ContentXElement())
        {
        }

        public ItemContainer? OutputContainer { get; set; }
    }
}
