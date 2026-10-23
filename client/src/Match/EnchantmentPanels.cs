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
            var title = enchantment.Source.Name + (enchantment.Count > 1 ? $" ×{enchantment.Count}" : "");
            var text = Describe(enchantment, weapon);
            var lines = 1 + (int)Math.Ceiling(Palette.Condensed.GetStringSize(text, HorizontalAlignment.Left, -1, 16).X / (Width - 24));
            var height = 30 + lines * 20;

            var box = Palette.Decor(new Vector2(preview.Size.X + Gap, y), new Vector2(Width, height),
                Palette.Box(new Color(0.1f, 0.09f, 0.08f, 0.95f), enchantment.FromAura ? Palette.Selected.Darkened(0.3f) : new Color("8a7a5c"), 2, 8));
            holder.AddChild(box);

            var name = Palette.MakeLabel(title, 17, Palette.Selected, Palette.CondensedBold, outline: 2);
            name.Position = new Vector2(12, 6);
            name.Size = new Vector2(Width - 24, 24);
            name.ClipText = true;
            box.AddChild(name);

            var body = Palette.MakeLabel(text, 16, Palette.Text, Palette.Condensed);
            body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            body.VerticalAlignment = VerticalAlignment.Top;
            body.Position = new Vector2(12, 30);
            body.Size = new Vector2(Width - 24, height - 34);
            box.AddChild(body);

            y += height + 6;
        }

        holder.Size = new Vector2(preview.Size.X + Gap + Width, Math.Max(preview.Size.Y, y));
        return holder;
    }

    /// <summary>"+2/+2", "+1 к атаке до конца хода", "Провокация", "Атака и здоровье стали 3/3".</summary>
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

        var text = string.Join("; ", parts);
        if (e.ThisTurn)
            text += " до конца хода";
        if (e.FromAura)
            text += " (пока действует аура)";
        return text.Length > 0 ? char.ToUpperInvariant(text[0]) + text[1..] : text;
    }

    private static string Signed(int value) => value >= 0 ? $"+{value}" : value.ToString();
}
