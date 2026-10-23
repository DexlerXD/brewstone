using BrewStone.Client.Ui;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Hosting;
using Godot;

namespace BrewStone.Client.Match;

/// <summary>
/// The boxes next to a card preview that say what changed it and why, like Hearthstone's
/// enchantments: "Murloc Warleader — +2 к атаке (аура)".
/// </summary>
public static class EnchantmentPanels
{
    private const float Width = 250;
    private const float Gap = 10;

    /// <summary>The preview with the boxes to its right; the preview itself if nothing changed it.</summary>
    public static Control Attach(Control preview, IReadOnlyList<EnchantmentView> enchantments, bool weapon = false)
    {
        if (enchantments.Count == 0)
            return preview;

        var holder = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        holder.AddChild(preview);

        var y = 0f;
        foreach (var enchantment in enchantments)
        {
            var title = enchantment.Source.Name;
            var text = Describe(enchantment, weapon);
            // A given Deathrattle: what it does (the adaptation's or the other card's text).
            var details = enchantment.Deathrattle ? Texts.CardText(enchantment.DeathrattleSource ?? enchantment.Source) : "";
            var lines = (text.Length > 0 ? Lines(text) : 0) + (details.Length > 0 ? Lines(Texts.StripBbcode(details)) : 0);
            var height = 34 + lines * 20;

            var box = Palette.Decor(new Vector2(preview.Size.X + Gap, y), new Vector2(Width, height),
                Palette.Box(new Color(0.1f, 0.09f, 0.08f, 0.95f), enchantment.FromAura ? Palette.Selected.Darkened(0.3f) : new Color("8a7a5c"), 2, 8));
            holder.AddChild(box);

            var name = Palette.MakeLabel(title, 17, Palette.Selected, Palette.CondensedBold, outline: 2);
            name.Position = new Vector2(12, 6);
            name.Size = new Vector2(Width - 24, 24);
            name.ClipText = true;
            box.AddChild(name);

            var body = new RichTextLabel
            {
                BbcodeEnabled = true,
                Text = Texts.Escape(text) + (details.Length > 0
                    ? (text.Length > 0 ? "\n" : "") + $"[color=#{Palette.TextDim.ToHtml(false)}]{details}[/color]"
                    : ""),
                Position = new Vector2(12, 30),
                Size = new Vector2(Width - 24, height - 32),
                ScrollActive = false,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            body.AddThemeFontSizeOverride("normal_font_size", 16);
            body.AddThemeFontSizeOverride("bold_font_size", 16);
            body.AddThemeFontOverride("normal_font", Palette.Condensed);
            body.AddThemeFontOverride("bold_font", Palette.CondensedBold);
            body.AddThemeColorOverride("default_color", Palette.Text);
            box.AddChild(body);

            y += height + 6;
        }

        holder.Size = new Vector2(preview.Size.X + Gap + Width, Math.Max(preview.Size.Y, y));
        return holder;
    }

    private static int Lines(string text) =>
        Math.Max(1, (int)Math.Ceiling(Palette.Condensed.GetStringSize(text, HorizontalAlignment.Left, -1, 16).X / (Width - 34)));

    /// <summary>"×2 +4/+4", "+1 к атаке до конца хода", "Провокация", "Атака и здоровье стали 3/3".</summary>
    public static string Describe(EnchantmentView e, bool weapon = false)
    {
        var parts = new List<string>();
        var healthWord = weapon ? "прочности" : "здоровью";
        if (e.SetAttack is { } setAttack && e.SetHealth is { } setHealth)
            parts.Add($"Атака и здоровье стали {setAttack}/{setHealth}");
        else if (e.SetAttack is { } attackOnly)
            parts.Add($"Атака стала {attackOnly}");
        else if (e.SetHealth is { } healthOnly)
            parts.Add($"Здоровье стало {healthOnly}");

        if (e.Attack != 0 && e.Health != 0)
            parts.Add($"{Signed(e.Attack)}/{Signed(e.Health)}");
        else if (e.Attack != 0)
            parts.Add($"{Signed(e.Attack)} к атаке");
        else if (e.Health != 0)
            parts.Add($"{Signed(e.Health)} к {healthWord}");

        if (e.Keywords != Keyword.None)
            parts.Add(string.Join(", ", Texts.KeywordNames(e.Keywords)));
        // The Deathrattle's own text goes below (see Attach); here only the ×N if that's all there is.

        var text = string.Join("; ", parts);
        if (e.ThisTurn)
            text += " до конца хода";
        if (e.FromAura)
            text += " (пока действует аура)";
        text = text.Length > 0 ? char.ToUpperInvariant(text[0]) + text[1..] : text;
        return e.Count > 1 ? $"×{e.Count} {text}".TrimEnd() : text;
    }

    private static string Signed(int value) => value >= 0 ? $"+{value}" : value.ToString();
}
