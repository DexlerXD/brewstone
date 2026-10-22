using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;
using Godot;

namespace BrewStone.Client.Ui;

/// <summary>Picks a <see cref="DeckSource"/>: a deck code, a random class deck or a starter deck.</summary>
public partial class DeckPicker : VBoxContainer
{
    private readonly OptionButton _choice = new();
    private readonly TextEdit _code = new()
    {
        PlaceholderText = "Вставьте код колоды (можно весь список из игры с ### и #)",
        WrapMode = TextEdit.LineWrappingMode.Boundary,
        CustomMinimumSize = new Vector2(0, 150),
        SizeFlagsVertical = SizeFlags.ExpandFill,
    };
    private readonly Label _about = Palette.MakeLabel("", 15, Palette.TextDim, Palette.Condensed);

    /// <summary>Raised when the choice or the code changes.</summary>
    public event Action? Changed;

    public DeckPicker()
    {
        AddThemeConstantOverride("separation", 8);
        SizeFlagsVertical = SizeFlags.ExpandFill;

        foreach (var key in DeckSource.Keys)
            _choice.AddItem(Label(key));
        _choice.ItemSelected += _ =>
        {
            UpdateControls();
            Changed?.Invoke();
        };
        AddChild(_choice);

        _code.TextChanged += () => Changed?.Invoke();
        AddChild(_code);

        _about.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_about);
        UpdateControls();
    }

    public DeckSource Value
    {
        get => new(DeckSource.Keys[Math.Max(0, _choice.Selected)], _code.Text);
        set
        {
            var index = DeckSource.Keys.ToList().FindIndex(k => k.Equals(value.Key, StringComparison.OrdinalIgnoreCase));
            _choice.Select(Math.Max(0, index));
            _code.Text = value.Code;
            UpdateControls();
        }
    }

    /// <summary>A deck key or a deck code (from the command line).</summary>
    public void SetFromText(string text)
    {
        Value = DeckSource.Keys.Any(k => k.Equals(text, StringComparison.OrdinalIgnoreCase))
            ? new DeckSource(text)
            : new DeckSource(DeckSource.CodeKey, text);
    }

    /// <summary>Menu label for a deck key.</summary>
    public static string Label(string key)
    {
        var source = new DeckSource(key);
        if (source.RandomClass is { } heroClass)
            return $"Случайная: {Texts.ClassName(heroClass)}";
        return key switch
        {
            DeckSource.CodeKey => "Код колоды",
            "mage" => "Стартовая: Маг",
            "warlock" => "Стартовая: Чернокнижник",
            "warrior" => "Стартовая: Воин",
            _ => key,
        };
    }

    /// <summary>Short description of someone's deck choice for a lobby.</summary>
    public static string Describe(DeckSource? deck, CardClass? heroClass)
    {
        if (deck is null)
            return "колода не выбрана";
        if (deck.Key == DeckSource.CodeKey)
            return heroClass is { } c ? $"{Texts.ClassName(c)}, код колоды" : "код колоды";
        return Label(deck.Key);
    }

    private void UpdateControls()
    {
        var key = DeckSource.Keys[Math.Max(0, _choice.Selected)];
        _code.Visible = key == DeckSource.CodeKey;
        _about.Text = key switch
        {
            DeckSource.CodeKey => "",
            _ when key.StartsWith("random-", StringComparison.Ordinal) =>
                "30 случайных карт класса из уже реализованных (с учётом формата). Новая колода при каждом выборе; «Заново» оставляет ту же.",
            _ => "Простая колода из базовых карт.",
        };
    }
}
