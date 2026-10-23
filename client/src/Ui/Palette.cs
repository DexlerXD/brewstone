using BrewStone.Engine.Cards;
using Godot;

namespace BrewStone.Client.Ui;

/// <summary>Colors, fonts and small factories for building the UI in code.</summary>
public static class Palette
{
    public static readonly Color Background = new("1d1a17");
    public static readonly Color Table = new("3a3127");
    public static readonly Color TableLine = new("5a4a38");
    public static readonly Color PanelBg = new("262320");
    public static readonly Color PanelLightBg = new("35302a");
    public static readonly Color Text = new("f2ead8");
    public static readonly Color TextDim = new("b5a98f");
    public static readonly Color Mana = new("2f6fd6");
    public static readonly Color AttackColor = new("e0a82e");
    public static readonly Color HealthColor = new("c8372d");
    public static readonly Color ArmorColor = new("8a8f96");
    public static readonly Color Buffed = new("6ee36a");
    public static readonly Color Damaged = new("ff6b5e");
    public static readonly Color Ready = new("5fe35a");
    public static readonly Color Targetable = new("ff8c2a");
    public static readonly Color Selected = new("ffe14d");
    public static readonly Color Frozen = new("8fd3ff");
    public static readonly Color Shield = new("ffd84a");
    public static readonly Color Error = new("ff7b6b");

    private static Font? _regular;
    private static Font? _bold;
    private static Font? _condensed;
    private static Font? _condensedBold;

    public static Font Regular => _regular ??= GD.Load<Font>("res://assets/fonts/DejaVuSans.ttf");

    public static Font Bold => _bold ??= GD.Load<Font>("res://assets/fonts/DejaVuSans-Bold.ttf");

    public static Font Condensed => _condensed ??= GD.Load<Font>("res://assets/fonts/DejaVuSansCondensed.ttf");

    public static Font CondensedBold => _condensedBold ??= GD.Load<Font>("res://assets/fonts/DejaVuSansCondensed-Bold.ttf");

    public static Color ClassColor(CardClass cardClass) => cardClass switch
    {
        CardClass.Druid => new Color("7a4e2d"),
        CardClass.Hunter => new Color("2f6b2c"),
        CardClass.Mage => new Color("3b5fa8"),
        CardClass.Paladin => new Color("a8862f"),
        CardClass.Priest => new Color("8e8e9c"),
        CardClass.Rogue => new Color("44434c"),
        CardClass.Shaman => new Color("2b3f8c"),
        CardClass.Warlock => new Color("6a3d8f"),
        CardClass.Warrior => new Color("8f2f2f"),
        _ => new Color("6f6253"),
    };

    public static Color RarityColor(Rarity rarity) => rarity switch
    {
        Rarity.Common => new Color("e8e8e8"),
        Rarity.Rare => new Color("3e8ef0"),
        Rarity.Epic => new Color("b04ef0"),
        Rarity.Legendary => new Color("f0a030"),
        _ => new Color("9a8f7a"),
    };

    public static StyleBoxFlat Box(Color background, Color? border = null, int borderWidth = 0, int radius = 8)
    {
        var box = new StyleBoxFlat
        {
            BgColor = background,
            BorderColor = border ?? background,
            AntiAliasing = true,
        };
        box.SetBorderWidthAll(borderWidth);
        box.SetCornerRadiusAll(radius);
        return box;
    }

    /// <summary>A plain panel that doesn't take mouse input (decoration).</summary>
    /// <summary>A soft shadow under the box (cards and minions lying on the table).</summary>
    public static StyleBoxFlat WithShadow(StyleBoxFlat box, int size = 10, float offset = 5, float alpha = 0.45f)
    {
        box.ShadowColor = new Color(0, 0, 0, alpha);
        box.ShadowSize = size;
        box.ShadowOffset = new Vector2(0, offset);
        return box;
    }

    public static Panel Decor(Vector2 position, Vector2 size, StyleBox style)
    {
        var panel = new Panel { Position = position, Size = size, MouseFilter = Control.MouseFilterEnum.Ignore };
        panel.AddThemeStyleboxOverride("panel", style);
        return panel;
    }

    public static Label MakeLabel(
        string text,
        int size,
        Color? color = null,
        Font? font = null,
        HorizontalAlignment align = HorizontalAlignment.Left,
        int outline = 0)
    {
        var label = new Label
        {
            Text = text,
            HorizontalAlignment = align,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color ?? Text);
        if (font is not null)
            label.AddThemeFontOverride("font", font);
        if (outline > 0)
        {
            label.AddThemeConstantOverride("outline_size", outline);
            label.AddThemeColorOverride("font_outline_color", Colors.Black);
        }

        return label;
    }

    /// <summary>A label placed at a fixed rectangle, centered in it.</summary>
    public static Label Placed(string text, int size, Vector2 position, Vector2 boxSize, Color? color = null, Font? font = null, int outline = 0)
    {
        // Clipping keeps the label's minimum width at zero. Otherwise the size set here (before the
        // label is in the tree and knows its font size) could be stretched to fit the text at the
        // default font size, and the text would end up off center.
        var label = MakeLabel(text, size, color, font, HorizontalAlignment.Center, outline);
        label.ClipText = true;
        label.Position = position;
        label.Size = boxSize;
        // A small box (the race plaque on a card in hand) can be lower than one line of text:
        // then the label grows up and down equally and stays centered on the box.
        label.GrowVertical = Control.GrowDirection.Both;
        return label;
    }

    /// <summary>A round stat badge (cost, attack, health) with a number in it.</summary>
    public static Control Badge(string text, Color color, Vector2 center, float diameter, int fontSize, Color? textColor = null)
    {
        var holder = new Control
        {
            Position = center - new Vector2(diameter, diameter) / 2,
            Size = new Vector2(diameter, diameter),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        holder.AddChild(Decor(Vector2.Zero, holder.Size, Box(color, Colors.Black, 2, (int)(diameter / 2))));
        holder.AddChild(Placed(text, fontSize, Vector2.Zero, holder.Size, textColor ?? Text, Bold, outline: Math.Max(3, fontSize / 6)));
        return holder;
    }

    public static Button MakeButton(string text, int fontSize = 18)
    {
        var button = new Button { Text = text, FocusMode = Control.FocusModeEnum.None };
        button.AddThemeFontSizeOverride("font_size", fontSize);
        return button;
    }

    private static GradientTexture2D? _ellipse;

    /// <summary>A white filled ellipse (a circle stretched to whatever rectangle shows it).</summary>
    public static GradientTexture2D Ellipse => _ellipse ??= RadialTexture(new[] { 0f, 0.985f, 1f },
        new[] { Colors.White, Colors.White, new Color(1, 1, 1, 0) });

    /// <summary>An elliptic ring: the outer <paramref name="thickness"/> (0..1 of the radius) in the color.</summary>
    public static GradientTexture2D EllipseRing(Color color, float thickness) =>
        RadialTexture(new[] { 0f, 1 - thickness - 0.015f, 1 - thickness, 0.985f, 1f },
            new[] { new Color(color, 0), new Color(color, 0), color, color, new Color(color, 0) });

    private static GradientTexture2D RadialTexture(float[] offsets, Color[] colors) => new()
    {
        Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = new Vector2(0.5f, 0.5f),
        FillTo = new Vector2(1f, 0.5f),
        Width = 256,
        Height = 256,
        Gradient = new Gradient { Offsets = offsets, Colors = colors },
    };

    /// <summary>A texture stretched over a rectangle (an ellipse, a ring).</summary>
    public static TextureRect Stretched(Texture2D texture, Vector2 position, Vector2 size, Color? modulate = null)
    {
        // Expand mode first: with the default mode the texture's own size would become the minimum size.
        var rect = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SelfModulate = modulate ?? Colors.White,
        };
        rect.Texture = texture;
        rect.Position = position;
        rect.Size = size;
        return rect;
    }

    public static void SetBorder(StyleBoxFlat box, Color color, int width)
    {
        box.BorderColor = color;
        box.SetBorderWidthAll(width);
    }
}
