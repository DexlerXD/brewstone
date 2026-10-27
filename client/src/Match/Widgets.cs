using BrewStone.Client.Ui;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Hosting;
using Godot;

namespace BrewStone.Client.Match;

/// <summary>Card pictures inside table widgets.</summary>
internal static class Art
{
    /// <summary>A rounded frame that shows the card's picture (slightly dimmed so text on it stays readable).</summary>
    public static Control Frame(Control parent, Vector2 position, Vector2 size, int radius, string cardId)
    {
        // "Only": the frame is not drawn, its shape just cuts the picture out (so it must be opaque).
        var frame = Palette.Decor(position, size, Palette.Box(Colors.White, radius: radius));
        frame.ClipChildren = CanvasItem.ClipChildrenMode.Only;
        parent.AddChild(frame);
        var picture = CardArt.Show(frame, cardId);
        picture.SelfModulate = new Color(0.82f, 0.82f, 0.82f);
        return frame;
    }
}

/// <summary>Something on the table that can be clicked and hovered.</summary>
public partial class Widget : Control
{
    private StyleBoxFlat? _glowStyle;
    private Panel? _glow;

    /// <summary>Left or right click.</summary>
    public event Action<MouseButton>? Clicked;

    /// <summary>The card to show enlarged while hovering, if any.</summary>
    public Func<Control?>? Preview { get; set; }

    public Widget()
    {
        MouseFilter = MouseFilterEnum.Stop;
        GuiInput += OnGuiInput;
    }

    /// <summary>
    /// A left press on a widget that can be dragged (a card in hand). Instead of <see cref="Clicked"/>:
    /// the screen decides on release whether it was a click or a drag.
    /// </summary>
    public event Action? DragPressed;

    private void OnGuiInput(InputEvent input)
    {
        if (input is InputEventMouseButton { Pressed: true } button
            && button.ButtonIndex is MouseButton.Left or MouseButton.Right)
        {
            AcceptEvent();
            if (button.ButtonIndex == MouseButton.Left && DragPressed is not null)
                DragPressed.Invoke();
            else
                Clicked?.Invoke(button.ButtonIndex);
        }
    }

    /// <summary>Adds a glow behind the widget, <paramref name="spread"/> px larger on each side.</summary>
    protected void AddGlow(float spread, int radius)
    {
        _glowStyle = Palette.Box(Palette.Ready, radius: radius);
        _glow = Palette.Decor(new Vector2(-spread, -spread), Size + new Vector2(spread, spread) * 2, _glowStyle);
        _glow.Visible = false;
        AddChild(_glow);
    }

    /// <summary>Draws the widget again from scratch (its own tweens on position and scale go on).</summary>
    protected void Rebuild(Action build)
    {
        foreach (var child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }

        _glow = null;
        _glowStyle = null;
        build();
    }

    public void SetGlow(Color? color)
    {
        if (_glow is null || _glowStyle is null)
            return;
        _glow.Visible = color is not null;
        if (color is { } c)
            _glowStyle.BgColor = c;
    }

    public Vector2 Center => GlobalPosition + Size / 2;
}

/// <summary>A card in a hand (face up or down).</summary>
public partial class HandCardWidget : Widget
{
    private CardFace? _face;

    public HandCardView Card { get; private set; } = null!;

    private float _scale;
    private PlayerView _owner = null!;

    public static HandCardWidget Create(HandCardView card, float scale, PlayerView owner)
    {
        var widget = new HandCardWidget { Card = card, Size = CardFace.BaseSize * scale, _scale = scale, _owner = owner };
        widget.Build();
        return widget;
    }

    /// <summary>The card's cost and stats at this point of an animation (a discount, a buff in hand).</summary>
    public void Restat(HandCardStats stats)
    {
        if (Card.Card is null || (Card.Cost == stats.Cost && Card.Attack == stats.Attack && Card.Health == stats.Health))
            return;
        Card = Card with { Cost = stats.Cost, Attack = stats.Attack, Health = stats.Health };
        Rebuild(Build);
    }

    private void Build()
    {
        var card = Card;
        var (scale, owner) = (_scale, _owner);
        if (card.Card is { } info)
        {
            _face = CardFace.Create(info, scale, card.Cost, card.Attack, card.Health, owner);
            AddChild(_face);
            AddUpgradeProgress(_face, card, scale);
            Preview = () =>
            {
                var preview = CardFace.Create(info, 1.3f, card.Cost, card.Attack, card.Health, owner);
                AddUpgradeProgress(preview, card, 1.3f);
                return EnchantmentPanels.Attach(WithCreator(preview, card.CreatedBy), card.Enchantments, info.Type == CardType.Weapon);
            };
        }
        else
        {
            AddChild(CardFace.Back(scale));
        }
    }

    public void Highlight(Color? color) => _face?.SetGlow(color);

    /// <summary>"Создано: Болтливая книга" under a card that didn't come from the deck, like in Hearthstone.</summary>
    private static Control WithCreator(Control preview, CardInfo? creator)
    {
        if (creator is null)
            return preview;

        var holder = new Control { MouseFilter = MouseFilterEnum.Ignore, Size = preview.Size + new Vector2(0, 44) };
        holder.AddChild(preview);
        var box = Palette.Decor(new Vector2(10, preview.Size.Y + 6), new Vector2(preview.Size.X - 20, 36),
            Palette.Box(new Color(0.1f, 0.09f, 0.08f, 0.95f), new Color("8a7a5c"), 2, 8));
        holder.AddChild(box);
        var label = Palette.Placed($"Создано: {creator.Name}", 15, Vector2.Zero, box.Size, Palette.Text, Palette.Condensed, 2);
        box.AddChild(label);
        return holder;
    }

    /// <summary>"1/3" at the bottom of a card that upgrades in hand (Spellstones).</summary>
    private static void AddUpgradeProgress(Control face, HandCardView card, float scale)
    {
        if (card.UpgradeProgress is not { } progress || card.UpgradeGoal is not { } goal)
            return;

        var size = new Vector2(64, 24) * scale;
        var position = new Vector2((CardFace.BaseSize.X * scale - size.X) / 2, 244 * scale);
        face.AddChild(Palette.Decor(position, size, Palette.Box(new Color(0.1f, 0.08f, 0.05f, 0.9f), Palette.Selected, 1, (int)(8 * scale))));
        var label = Palette.Placed($"{progress}/{goal}", (int)Math.Max(8, 14 * scale), position, size, Palette.Selected, Palette.Bold, 2);
        label.TooltipText = "До улучшения";
        face.AddChild(label);
    }
}

/// <summary>A minion on the board.</summary>
public partial class MinionWidget : Widget
{
    public static readonly Vector2 TokenSize = new(130, 170);

    public MinionView Minion { get; private set; } = null!;

    private PlayerView _owner = null!;

    public static MinionWidget Create(MinionView minion, PlayerView owner)
    {
        var widget = new MinionWidget { Minion = minion, Size = TokenSize, _owner = owner };
        widget.Build(owner);
        return widget;
    }

    /// <summary>Shows the stats it has at this point of an animation (health dropping on the hit).</summary>
    public void Restat(CharacterStats stats)
    {
        var updated = Minion with
        {
            Attack = stats.Attack,
            Health = stats.Health,
            MaxHealth = stats.MaxHealth,
            Keywords = stats.Keywords,
            Frozen = stats.Frozen,
            Silenced = stats.Silenced,
            Immune = stats.Immune,
            HasDeathrattle = stats.HasDeathrattle,
            HasTrigger = stats.HasTrigger,
        };
        if (updated == Minion)
            return;
        Minion = updated;
        Rebuild(() => Build(_owner));
    }

    private void Build(PlayerView owner)
    {
        var m = Minion;
        var size = TokenSize;
        AddGlow(7, 62);

        if (m.Keywords.HasFlag(Keyword.Taunt))
        {
            // A heavy grey frame around the token, like a shield.
            AddChild(Palette.Decor(new Vector2(-5, -5), size + new Vector2(10, 10),
                Palette.Box(new Color("7d7d7d"), new Color("2b2b2b"), 4, 18)));
        }

        var body = Palette.WithShadow(Palette.Box(Palette.ClassColor(m.Card.Class).Darkened(0.35f), Colors.Black, 3, 58));
        if (m.Keywords.HasFlag(Keyword.DivineShield))
            Palette.SetBorder(body, Palette.Shield, 6);
        var bodyPanel = Palette.Decor(Vector2.Zero, size, body);
        AddChild(bodyPanel);
        var art = Art.Frame(this, new Vector2(4, 4), size - new Vector2(8, 8), 54, m.Card.Id);
        if (m.Keywords.HasFlag(Keyword.Stealth))
        {
            bodyPanel.Modulate = new Color(1, 1, 1, 0.55f);
            art.Modulate = new Color(0.8f, 0.8f, 0.9f, 0.5f);
        }

        var name = Palette.MakeLabel(m.Card.Name, 13, m.Silenced ? Palette.TextDim : Palette.Text, Palette.CondensedBold,
            HorizontalAlignment.Center, outline: 3);
        name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        name.Position = new Vector2(8, 22);
        name.Size = new Vector2(size.X - 16, 52);
        AddChild(name);

        var icons = new List<string>();
        if (m.HasDeathrattle) icons.Add("☠");
        if (m.HasTrigger) icons.Add("⚡");
        if (m.Keywords.HasFlag(Keyword.Poisonous)) icons.Add("☣");
        if (m.Keywords.HasFlag(Keyword.Lifesteal)) icons.Add("♥");
        if (m.Keywords.HasFlag(Keyword.Windfury)) icons.Add("≡");
        if (m.Keywords.HasFlag(Keyword.Elusive)) icons.Add("◆");
        if (m.SpellDamage > 0) icons.Add($"✦{m.SpellDamage}");
        if (m.Immune) icons.Add("∞");
        if (m.Silenced) icons.Add("✖");
        AddChild(Palette.Placed(string.Join(" ", icons), 18, new Vector2(0, 78), new Vector2(size.X, 30), Palette.Selected, Palette.Bold, 3));

        if (m.Sleeping && !m.Dormant)
            AddChild(Palette.Placed("z z", 16, new Vector2(0, 104), new Vector2(size.X, 22), Palette.TextDim, Palette.Bold, 2));

        if (m.Dormant)
        {
            // Dormant: out of play until it wakes up. Greyed out, no stats that matter.
            bodyPanel.Modulate = new Color(0.55f, 0.55f, 0.65f, 0.8f);
            art.Modulate = new Color(0.45f, 0.45f, 0.6f, 0.8f);
            AddChild(Palette.Placed("☾ спит", 16, new Vector2(0, 104), new Vector2(size.X, 22), new Color("c9c3ff"), Palette.Bold, 2));
        }

        if (m.Keywords.HasFlag(Keyword.DivineShield))
        {
            // A golden bubble around the minion.
            var bubble = Palette.Box(new Color(1f, 0.85f, 0.3f, 0.16f), new Color(1f, 0.88f, 0.4f, 0.9f), 3, 70);
            bubble.ShadowColor = new Color(1f, 0.85f, 0.3f, 0.45f);
            bubble.ShadowSize = 10;
            AddChild(Palette.Decor(new Vector2(-8, -8), size + new Vector2(16, 16), bubble));
        }

        if (m.Frozen)
        {
            AddChild(Palette.Decor(Vector2.Zero, size, Palette.Box(new Color(0.55f, 0.82f, 1f, 0.45f), Palette.Frozen, 3, 58)));
            AddChild(Palette.Placed("❄", 40, new Vector2(0, 40), new Vector2(size.X, 60), Colors.White, Palette.Bold, 4));
        }

        var attackColor = m.Attack > m.Card.Attack ? Palette.Buffed : m.Attack < m.Card.Attack ? Palette.Damaged : (Color?)null;
        var healthColor = m.IsDamaged ? Palette.Damaged : m.MaxHealth > m.Card.Health ? Palette.Buffed : (Color?)null;
        AddChild(Palette.Badge(m.Attack.ToString(), Palette.AttackColor, new Vector2(22, size.Y - 20), 42, 22, attackColor));
        AddChild(Palette.Badge(m.Health.ToString(), Palette.HealthColor, new Vector2(size.X - 22, size.Y - 20), 42, 22, healthColor));

        var keywords = Texts.KeywordNames(m.Keywords).ToList();
        if (m.Frozen) keywords.Add("Заморожено");
        if (m.Silenced) keywords.Add("Немота");
        if (m.Immune) keywords.Add("Неуязвимость");
        if (m.Dormant) keywords.Add("Спит: не атакует, на него нельзя воздействовать");
        else if (m.Sleeping) keywords.Add("Только что призвано");
        TooltipText = keywords.Count > 0 ? string.Join(", ", keywords) : "";

        var card = m.Card;
        var attack = m.Attack;
        var health = m.Health;
        var enchantments = m.Enchantments;
        Preview = () => EnchantmentPanels.Attach(CardFace.Create(card, 1.3f, null, attack, health, owner), enchantments);
    }
}

/// <summary>A hero portrait with health, armor and attack.</summary>
public partial class HeroWidget : Widget
{
    public static readonly Vector2 PortraitSize = new(160, 160);

    public HeroView Hero { get; private set; } = null!;

    private PlayerView _owner = null!;

    public static HeroWidget Create(HeroView hero, PlayerView owner)
    {
        var widget = new HeroWidget { Hero = hero, Size = PortraitSize, _owner = owner };
        widget.Build(owner);
        return widget;
    }

    public void Restat(CharacterStats stats)
    {
        var updated = Hero with
        {
            Attack = stats.Attack,
            Health = stats.Health,
            MaxHealth = stats.MaxHealth,
            Armor = stats.Armor,
            Frozen = stats.Frozen,
            Immune = stats.Immune,
            Stealth = stats.Stealth,
        };
        if (updated == Hero)
            return;
        Hero = updated;
        Rebuild(() => Build(_owner));
    }

    private void Build(PlayerView owner)
    {
        var h = Hero;
        AddGlow(7, 30);

        var style = Palette.WithShadow(Palette.Box(Palette.ClassColor(h.Card.Class), Colors.Black, 3, 26));
        if (h.Immune)
            Palette.SetBorder(style, Colors.White, 6);
        var portrait = Palette.Decor(Vector2.Zero, Size, style);
        AddChild(portrait);
        AddChild(Palette.Decor(new Vector2(12, 12), Size - new Vector2(24, 52), Palette.Box(Palette.ClassColor(h.Card.Class).Darkened(0.45f), radius: 20)));
        var art = Art.Frame(this, new Vector2(12, 12), Size - new Vector2(24, 52), 20, h.Card.Id);
        if (h.Stealth)
        {
            portrait.Modulate = new Color(1, 1, 1, 0.55f);
            art.Modulate = new Color(0.8f, 0.8f, 0.9f, 0.5f);
        }

        var name = Palette.MakeLabel(h.Card.Name, 15, Palette.Text, Palette.CondensedBold, HorizontalAlignment.Center, outline: 3);
        name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        name.Position = new Vector2(10, 18);
        name.Size = new Vector2(Size.X - 20, 50);
        AddChild(name);
        AddChild(Palette.Placed(owner.Name, 13, new Vector2(10, 68), new Vector2(Size.X - 20, 22), Palette.TextDim, Palette.Condensed, 2));

        if (h.Frozen)
        {
            AddChild(Palette.Decor(Vector2.Zero, Size, Palette.Box(new Color(0.55f, 0.82f, 1f, 0.45f), Palette.Frozen, 3, 26)));
            AddChild(Palette.Placed("❄", 44, new Vector2(0, 30), new Vector2(Size.X, 60), Colors.White, Palette.Bold, 4));
        }

        AddChild(Palette.Badge(h.Health.ToString(), Palette.HealthColor, new Vector2(Size.X - 20, Size.Y - 22), 48, 24,
            h.IsDamaged ? Palette.Damaged : null));
        if (h.Attack > 0)
            AddChild(Palette.Badge(h.Attack.ToString(), Palette.AttackColor, new Vector2(20, Size.Y - 22), 48, 24));
        if (h.Armor > 0)
        {
            // A grey shield behind the armor number.
            var shield = Palette.Box(new Color("6f747c"), new Color("c8ccd2"), 2, 10);
            shield.CornerRadiusBottomLeft = 22;
            shield.CornerRadiusBottomRight = 22;
            AddChild(Palette.Decor(new Vector2(Size.X - 44, Size.Y - 96), new Vector2(48, 54), shield));
            AddChild(Palette.Placed(h.Armor.ToString(), 20, new Vector2(Size.X - 44, Size.Y - 92), new Vector2(48, 40), Colors.White, Palette.Bold, 4));
        }

        TooltipText = h.Frozen ? "Заморожен" : h.Immune ? "Неуязвимость" : h.Stealth ? "Маскировка" : "";
        var card = h.Card;
        Preview = () => EnchantmentPanels.Attach(CardFace.Create(card, 1.3f, null, h.Attack, h.Health, owner), h.Enchantments);
    }
}

/// <summary>Round hero power button.</summary>
public partial class HeroPowerWidget : Widget
{
    public static HeroPowerWidget Create(HeroPowerView power, PlayerView owner)
    {
        var widget = new HeroPowerWidget { Size = new Vector2(96, 96) };
        widget.AddGlow(6, 54);
        var style = Palette.Box(power.UsedThisTurn ? new Color("2b2620") : new Color("4a3b2a"), Palette.AttackColor.Darkened(0.3f), 3, 48);
        widget.AddChild(Palette.Decor(Vector2.Zero, widget.Size, style));
        var art = Art.Frame(widget, new Vector2(3, 3), widget.Size - new Vector2(6, 6), 45, power.Card.Id);
        if (power.UsedThisTurn || power.Disabled)
            art.Modulate = new Color(0.4f, 0.4f, 0.4f);
        var name = Palette.MakeLabel(power.Card.Name, 10, power.UsedThisTurn ? Palette.TextDim : Palette.Text, Palette.CondensedBold,
            HorizontalAlignment.Center, outline: 2);
        name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        name.Position = new Vector2(8, 34);
        name.Size = new Vector2(80, 50);
        widget.AddChild(name);
        widget.AddChild(Palette.Badge(power.Cost.ToString(), Palette.Mana, new Vector2(48, 6), 32, 17));
        if (power.UsedThisTurn)
            widget.AddChild(Palette.Placed("✔", 26, new Vector2(0, 50), new Vector2(96, 40), Palette.TextDim, Palette.Bold, 2));
        else if (power.Disabled)
            widget.AddChild(Palette.Placed("✖", 30, new Vector2(0, 46), new Vector2(96, 44), Palette.Damaged, Palette.Bold, 3));
        widget.TooltipText = power.Passive ? "Пассивная сила героя" : power.Disabled ? "Силы героев отключены" : "";

        var card = power.Card;
        widget.Preview = () => CardFace.Create(card, 1.3f, power.Cost, owner: owner);
        return widget;
    }
}

public partial class WeaponWidget : Widget
{
    private WeaponView _weapon = null!;
    private PlayerView _owner = null!;

    public static WeaponWidget Create(WeaponView weapon, PlayerView owner)
    {
        var widget = new WeaponWidget { Size = new Vector2(104, 104), _weapon = weapon, _owner = owner };
        widget.Build();
        return widget;
    }

    /// <summary>Attack and durability at this point of an animation (a swing, a buff).</summary>
    public void Restat(WeaponStats stats)
    {
        if (_weapon.Attack == stats.Attack && _weapon.Durability == stats.Durability)
            return;
        _weapon = _weapon with { Attack = stats.Attack, Durability = stats.Durability };
        Rebuild(Build);
    }

    private void Build()
    {
        var (weapon, owner) = (_weapon, _owner);
        AddChild(Palette.Decor(Vector2.Zero, Size, Palette.Box(new Color("3b3b40"), Colors.Black, 3, 52)));
        Art.Frame(this, new Vector2(3, 3), Size - new Vector2(6, 6), 49, weapon.Card.Id);
        var name = Palette.MakeLabel(weapon.Card.Name, 11, Palette.Text, Palette.CondensedBold, HorizontalAlignment.Center, outline: 2);
        name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        name.Position = new Vector2(8, 16);
        name.Size = new Vector2(88, 50);
        AddChild(name);
        AddChild(Palette.Badge(weapon.Attack.ToString(), Palette.AttackColor, new Vector2(20, 84), 38, 20,
            weapon.Attack > weapon.Card.Attack ? Palette.Buffed : null));
        AddChild(Palette.Badge(weapon.Durability.ToString(), Palette.ArmorColor, new Vector2(84, 84), 38, 20,
            weapon.Durability < weapon.Card.Durability ? Palette.Damaged : weapon.Durability > weapon.Card.Durability ? Palette.Buffed : null));
        TooltipText = string.Join(", ", Texts.KeywordNames(weapon.Keywords));
        Preview = () => EnchantmentPanels.Attach(
            CardFace.Create(weapon.Card, 1.3f, null, weapon.Attack, weapon.Durability, owner), weapon.Enchantments, weapon: true);
    }
}

/// <summary>An active Quest: a golden badge with the progress; hover shows the card.</summary>
public partial class QuestWidget : Widget
{
    public static QuestWidget Create(QuestView quest, PlayerView owner)
    {
        var widget = new QuestWidget { Size = new Vector2(64, 38) };
        widget.AddChild(Palette.Decor(Vector2.Zero, widget.Size, Palette.Box(new Color("6b4a12"), Palette.Selected, 2, 12)));
        widget.AddChild(Palette.Placed($"{quest.Progress}/{quest.Goal}", 17, Vector2.Zero, widget.Size, Palette.Selected, Palette.Bold, 3));
        widget.TooltipText = $"Задание: {quest.Card.Name} ({quest.Progress}/{quest.Goal})";
        var card = quest.Card;
        widget.Preview = () => CardFace.Create(card, 1.3f, owner: owner);
        return widget;
    }
}

/// <summary>A secret: "?" in the class color, or the card if the viewer may see it.</summary>
public partial class SecretWidget : Widget
{
    public static SecretWidget Create(SecretView secret, PlayerView owner)
    {
        var widget = new SecretWidget { Size = new Vector2(38, 38) };
        widget.AddChild(Palette.Decor(Vector2.Zero, widget.Size, Palette.Box(Palette.ClassColor(secret.Class), Palette.Selected, 2, 19)));
        widget.AddChild(Palette.Placed(secret.Card is null ? "?" : "!", 20, Vector2.Zero, widget.Size, Palette.Selected, Palette.Bold, 3));
        widget.TooltipText = secret.Card is null ? $"Секрет ({Texts.ClassName(secret.Class)})" : "";
        if (secret.Card is { } card)
            widget.Preview = () => CardFace.Create(card, 1.3f, owner: owner);
        return widget;
    }
}
