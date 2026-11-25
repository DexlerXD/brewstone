using BrewStone.Client.Decks;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;
using Godot;

namespace BrewStone.Client.Ui;

/// <summary>
/// Picks a <see cref="DeckSource"/>: a saved deck, a deck code or a starter deck. (Random class decks
/// are still there for the command line, but not in the menu.)
/// A saved deck is a deck code underneath, so it works everywhere a code does (also over the network).
/// </summary>
public partial class DeckPicker : VBoxContainer
{
    private readonly OptionButton _choice = new();
    private readonly TextEdit _code = new()
    {
        PlaceholderText = "Вставьте код колоды (можно весь список из игры с ### и #). Подходят и коды из нынешнего Hearthstone.",
        WrapMode = TextEdit.LineWrappingMode.Boundary,
        CustomMinimumSize = new Vector2(0, 150),
        SizeFlagsVertical = SizeFlags.ExpandFill,
    };
    private readonly Label _about = Palette.MakeLabel("", 15, Palette.TextDim, Palette.Condensed);

    /// <summary>The fixed menu entries, before the saved decks.</summary>
    private static readonly IReadOnlyList<string> MenuKeys = DeckSource.Keys.Where(k => !new DeckSource(k).IsRandom && !DeckSource.WitchwoodRecipes.ContainsKey(k) && !DeckSource.BoomsdayRecipes.ContainsKey(k)).ToList();

    /// <summary>Menu entries after <see cref="MenuKeys"/>.</summary>
    private List<SavedDeck> _saved = new();

    private int _checkVersion;

    /// <summary>Raised when the choice or the code changes.</summary>
    public event Action? Changed;

    /// <summary>The card data to check pasted codes against (null: no check).</summary>
    public Func<CardDatabase?>? Cards { get; set; }
    public Func<GameFormat?>? Format { get; set; }

    public DeckPicker()
    {
        AddThemeConstantOverride("separation", 8);
        SizeFlagsVertical = SizeFlags.ExpandFill;

        _choice.ItemSelected += _ =>
        {
            UpdateControls();
            Changed?.Invoke();
        };
        AddChild(_choice);

        _code.TextChanged += () =>
        {
            CheckCode();
            Changed?.Invoke();
        };
        AddChild(_code);

        _about.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_about);
        ReloadSavedDecks();
    }

    public override void _Ready() => Callable.From(ReloadSavedDecks).CallDeferred();

    /// <summary>Reads the saved decks again (after the deck editor), keeping the current choice.</summary>
    public void ReloadSavedDecks()
    {
        var wasSaved = _choice.ItemCount > 0 && IsSavedSelected;
        var current = _choice.ItemCount > 0 ? Value : null;
        var cards = IsInsideTree() ? Cards?.Invoke() : null;
        var format = IsInsideTree() ? Format?.Invoke() : null;
        _saved = DeckStore.Load().Where(d => !IsInsideTree() || DeckStore.MatchesFormat(d, format, cards)).ToList();
        _choice.Clear();
        foreach (var key in MenuKeys)
            _choice.AddItem(Label(key));
        foreach (var deck in _saved)
            _choice.AddItem($"Моя колода: {deck.Name}");
        if (current is not null)
            Value = wasSaved && !_saved.Any(d => d.Code.Trim() == current.Code.Trim())
                ? new DeckSource(DeckSource.CodeKey) : current;
        else
            UpdateControls();
    }

    private bool IsSavedSelected => _choice.Selected >= MenuKeys.Count;

    public DeckSource Value
    {
        get
        {
            if (IsSavedSelected)
                return new DeckSource(DeckSource.CodeKey, _saved[_choice.Selected - MenuKeys.Count].Code);
            return new DeckSource(MenuKeys[Math.Max(0, _choice.Selected)], _code.Text);
        }
        set
        {
            if (DeckSource.WitchwoodRecipes.TryGetValue(value.Key, out var recipe) || DeckSource.BoomsdayRecipes.TryGetValue(value.Key, out recipe))
                value = new DeckSource(DeckSource.CodeKey, recipe);
            var saved = value.Key == DeckSource.CodeKey
                ? _saved.FindIndex(d => d.Code.Trim() == value.Code.Trim())
                : -1;
            if (saved >= 0)
            {
                _choice.Select(MenuKeys.Count + saved);
            }
            else if (MenuKeys.ToList().FindIndex(k => k.Equals(value.Key, StringComparison.OrdinalIgnoreCase)) is var index and >= 0)
            {
                _choice.Select(index);
                _code.Text = value.Code;
            }
            else
            {
                // A random deck from older settings: the first saved deck, or a starter deck.
                _choice.Select(_saved.Count > 0 ? MenuKeys.Count : MenuKeys.ToList().IndexOf("mage"));
            }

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

    /// <summary>What a deck code import found, in Russian ("" if nothing special).</summary>
    public static string DescribeImport(DeckImport import)
    {
        var notes = new List<string> { $"{Texts.ClassName(import.Setup.Hero.Class)}, {import.Setup.Deck.Count} карт." };
        if (import.Remapped > 0)
            notes.Add($"Карт из нынешнего Hearthstone заменено на версии 2017 года: {import.Remapped}.");
        if (import.HeroSkinReplaced)
            notes.Add("Облик героя заменён на обычного героя класса.");
        if (import.RepairedCode is not null)
            notes.Add($"Код был повреждён (исправлено символов: {import.RepairedCharacters}) — проверьте колоду в редакторе.");
        return string.Join(" ", notes);
    }

    private void UpdateControls()
    {
        var saved = IsSavedSelected;
        var key = saved ? DeckSource.CodeKey : MenuKeys[Math.Max(0, _choice.Selected)];
        _code.Visible = key == DeckSource.CodeKey && !saved;
        _about.Text = key switch
        {
            _ when saved => "Колода из редактора колод.",
            DeckSource.CodeKey => "",
            _ => "Простая колода из базовых карт.",
        };
        if (_code.Visible)
            CheckCode();
    }

    /// <summary>Checks the pasted code again, e.g. after the card data changed (another format).</summary>
    public void Revalidate()
    {
        if (_code.Visible)
            CheckCode();
    }

    /// <summary>Reads the pasted code in the background (repairing a damaged code can take a few seconds).</summary>
    private void CheckCode()
    {
        var version = ++_checkVersion;
        var text = _code.Text;
        if (text.Trim().Length == 0 || Cards?.Invoke() is not { } cards)
        {
            _about.Text = "";
            return;
        }

        _about.Text = "Проверяю код…";
        Task.Run(() =>
        {
            string message;
            try
            {
                message = DescribeImport(DeckImport.Read(text, cards, "?"));
            }
            catch (Exception e) when (e is ArgumentException or FormatException)
            {
                message = Texts.Error(e.Message);
            }

            Callable.From(() =>
            {
                if (version == _checkVersion && IsInstanceValid(this))
                    _about.Text = message;
            }).CallDeferred();
        });
    }
}
