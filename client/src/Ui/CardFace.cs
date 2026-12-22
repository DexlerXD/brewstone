using BrewStone.Engine.Cards;
using BrewStone.Engine.Hosting;
using Godot;

namespace BrewStone.Client.Ui;

/// <summary>
/// A card drawn from its data: cost, name, type, text and stats. No art (card images are
/// Blizzard's), the frame is colored by class and rarity instead.
/// Base size is 200×280; <see cref="Create"/> takes a scale.
/// </summary>
public partial class CardFace : Control
{
    private enum ArtShape
    {
        Oval,
        Rectangle,
    }

    public static readonly Vector2 BaseSize = new(200, 280);

    private Panel? _glow;
    private StyleBoxFlat? _glowStyle;

    /// <param name="cost">Current cost (null: printed cost).</param>
    /// <param name="attack">Current attack (null: printed).</param>
    /// <param name="health">Current health or durability (null: printed).</param>
    public static CardFace Create(CardInfo card, float scale, int? cost = null, int? attack = null, int? health = null, PlayerView? owner = null)
    {
        var face = new CardFace { Size = BaseSize * scale, MouseFilter = MouseFilterEnum.Ignore };
        face.Build(card, scale, cost ?? card.Cost, attack ?? card.Attack,
            health ?? (card.Type == CardType.Weapon ? card.Durability : card.Health), owner);
        return face;
    }

    /// <summary>The back of a card (opponent's hand, hidden cards).</summary>
    public static Control Back(float scale)
    {
        var size = BaseSize * scale;
        var back = new Control { Size = size, MouseFilter = MouseFilterEnum.Ignore };
        back.AddChild(Palette.Decor(Vector2.Zero, size, Palette.Box(new Color("5b3a1e"), new Color("2a1a0c"), Math.Max(2, (int)(5 * scale)), (int)(14 * scale))));
        back.AddChild(Palette.Decor(size * 0.12f, size * 0.76f, Palette.Box(new Color("7a5129"), new Color("c79a4a"), Math.Max(1, (int)(3 * scale)), (int)(10 * scale))));
        back.AddChild(Palette.Placed("B", (int)(70 * scale), Vector2.Zero, size, new Color("e8c27a"), Palette.Bold, outline: (int)(6 * scale)));
        return back;
    }

    /// <summary>Shows or hides a colored glow around the card (playable, selected...).</summary>
    public void SetGlow(Color? color)
    {
        if (_glow is null || _glowStyle is null)
            return;
        _glow.Visible = color is not null;
        if (color is { } c)
            _glowStyle.BgColor = c;
    }

    private void Build(CardInfo card, float s, int cost, int attack, int health, PlayerView? owner)
    {
        Vector2 V(float x, float y) => new(x * s, y * s);
        int F(float size) => Math.Max(6, (int)Math.Round(size * s));

        _glowStyle = Palette.Box(Palette.Ready, radius: F(18));
        _glow = Palette.Decor(V(-6, -6), V(212, 292), _glowStyle);
        _glow.Visible = false;
        AddChild(_glow);

        var classColor = Palette.ClassColor(card.Class);
        AddChild(Palette.Decor(Vector2.Zero, V(200, 280), Palette.WithShadow(
            Palette.Box(classColor.Darkened(0.35f), Colors.Black, Math.Max(1, F(3)), F(14)), F(10), F(5))));

        // Art: an oval for minions and heroes, a circle for weapons and hero powers, a rectangle for
        // spells, like in the game. The card's picture if there is one (see CardArt), else its type.
        var (artPosition, artSize, shape) = card.Type switch
        {
            CardType.Minion or CardType.Hero => (V(38, 6), V(124, 156), ArtShape.Oval),
            CardType.Weapon or CardType.HeroPower => (V(34, 10), V(132, 132), ArtShape.Oval),
            _ => (V(20, 16), V(160, 118), ArtShape.Rectangle),
        };
        var artBorder = classColor.Lightened(0.25f);
        Control artFrame;
        if (shape == ArtShape.Oval)
        {
            AddChild(Palette.Stretched(Palette.Ellipse, artPosition, artSize, classColor.Darkened(0.6f)));
            // The ellipse's shape cuts the picture out ("Only": the ellipse itself isn't drawn).
            artFrame = Palette.Decor(artPosition, artSize, new StyleBoxTexture { Texture = Palette.Ellipse });
            artFrame.ClipChildren = ClipChildrenMode.Only;
        }
        else
        {
            artFrame = Palette.Decor(artPosition, artSize, Palette.Box(classColor.Darkened(0.6f), radius: F(10)));
            artFrame.ClipChildren = ClipChildrenMode.AndDraw;
        }

        AddChild(artFrame);
        var kindLabel = Palette.Placed(Texts.TypeName(card.Type), F(13), artPosition + new Vector2(0, artSize.Y / 2 - F(22)),
            new Vector2(artSize.X, F(26)), Palette.TextDim, Palette.Condensed);
        var idLabel = Palette.Placed(card.Id, F(9), artPosition + new Vector2(0, artSize.Y / 2 + F(4)),
            new Vector2(artSize.X, F(16)), new Color(1, 1, 1, 0.35f), Palette.Condensed);
        AddChild(kindLabel);
        AddChild(idLabel);
        CardArt.Show(artFrame, card.Id, ArtKind.Art, () =>
        {
            kindLabel.Visible = false;
            idLabel.Visible = false;
        });
        if (shape == ArtShape.Oval)
        {
            AddChild(Palette.Stretched(Palette.EllipseRing(artBorder, 0.035f), artPosition, artSize));
        }
        else
        {
            var border = Palette.Box(new Color(0, 0, 0, 0), artBorder, Math.Max(1, F(3)), F(10));
            border.DrawCenter = false;
            AddChild(Palette.Decor(artPosition, artSize, border));
        }

        // Name banner.
        AddChild(Palette.Decor(V(6, 128), V(188, 32), Palette.Box(new Color("1b1814"), classColor.Lightened(0.25f), Math.Max(1, F(2)), F(6))));
        // The biggest font size that fits the banner.
        var nameSize = F(15);
        while (nameSize > 6 && Palette.CondensedBold.GetStringSize(card.Name, HorizontalAlignment.Left, -1, nameSize).X > 178 * s)
            nameSize--;
        AddChild(Palette.Placed(card.Name, nameSize, V(8, 128), V(184, 32), Palette.Text, Palette.CondensedBold, outline: F(3)));
        AddChild(Palette.Decor(V(94, 157), V(12, 12), Palette.Box(Palette.RarityColor(card.Rarity), Colors.Black, 1, F(6))));

        // Rules text.
        var text = Texts.CardText(card, owner);
        if (text.Length > 0)
        {
            var plain = Texts.StripBbcode(text).Length;
            var textSize = plain switch { > 150 => 10.5f, > 110 => 11.5f, > 70 => 12.5f, _ => 14f };
            var rich = new RichTextLabel
            {
                BbcodeEnabled = true,
                Text = "[center]" + text + "[/center]",
                Position = V(12, 170),
                Size = V(176, card.Type is CardType.Minion or CardType.Weapon ? 66 : 80),
                ScrollActive = false,
                FitContent = false,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = MouseFilterEnum.Ignore,
                VerticalAlignment = VerticalAlignment.Center,
            };
            rich.AddThemeFontSizeOverride("normal_font_size", F(textSize));
            rich.AddThemeFontSizeOverride("bold_font_size", F(textSize));
            rich.AddThemeFontOverride("normal_font", Palette.Condensed);
            rich.AddThemeFontOverride("bold_font", Palette.CondensedBold);
            rich.AddThemeColorOverride("default_color", Palette.Text);
            rich.AddThemeConstantOverride("line_separation", 0);
            // Measure actual wrapped lines with the active fonts after entering the tree.
            rich.Ready += () =>
            {
                var size = F(textSize);
                while (size > 6 && rich.GetContentHeight() > rich.Size.Y)
                {
                    size--;
                    rich.AddThemeFontSizeOverride("normal_font_size", size);
                    rich.AddThemeFontSizeOverride("bold_font_size", size);
                }
            };
            AddChild(rich);
        }

        // A starting hero has no cost to show (hero cards that are played, like Death Knights, do).
        if (!(card.Type == CardType.Hero && card.Cost == 0))
            AddChild(Palette.Badge(cost.ToString(), Palette.Mana, V(24, 24), 46 * s, F(26),
            cost < card.Cost ? Palette.Buffed : cost > card.Cost ? Palette.Damaged : null));

        if (card.Race != Race.None && card.Type == CardType.Minion)
        {
            // The race on a plaque at the bottom, between attack and health, like in the game.
            AddChild(Palette.Decor(V(58, 250), V(84, 18), Palette.Box(new Color("1b1814"), classColor.Lightened(0.25f), 1, F(6))));
            AddChild(new CenteredText(Texts.RaceName(card.Race), Palette.CondensedBold, F(11), Palette.Text, F(2), V(58, 250), V(84, 18)));
        }

        if (card.Type is CardType.Minion or CardType.Weapon)
        {
            var printedHealth = card.Type == CardType.Weapon ? card.Durability : card.Health;
            AddChild(Palette.Badge(attack.ToString(), Palette.AttackColor, V(24, 258), 44 * s, F(24),
                attack > card.Attack ? Palette.Buffed : attack < card.Attack ? Palette.Damaged : null));
            AddChild(Palette.Badge(health.ToString(), card.Type == CardType.Weapon ? Palette.ArmorColor : Palette.HealthColor,
                V(176, 258), 44 * s, F(24),
                health > printedHealth ? Palette.Buffed : health < printedHealth ? Palette.Damaged : null));
        }
    }
}
