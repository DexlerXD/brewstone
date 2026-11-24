using BrewStone.Client.Menu;
using BrewStone.Client.Ui;
using BrewStone.Engine;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Hosting;
using Godot;

namespace BrewStone.Client.Decks;

/// <summary>
/// Deck editor: saved decks on the left, the cards of the deck's class in the middle (by pages,
/// like in Hearthstone), the deck itself on the right. Imports deck codes (also today's and
/// damaged ones) and shows the December 2017 code to copy.
/// </summary>
public partial class DeckEditor : Control
{
    private const int Columns = 5;
    private const int Rows = 2;
    private const int PageSize = Columns * Rows;
    private const float CardScale = 0.92f;

    private CardDatabase? _cards;
    private List<SavedDeck> _saved = new();
    private int _selected = -1;
    private List<int> _visibleSaved = new();
    private int _loadedFormatIndex;

    private string _name = "";
    private CardDefinition? _hero;
    private readonly List<CardDefinition> _deck = new();
    private bool _dirty;

    private List<CardDefinition> _pool = new();
    private int _page;
    private int? _costFilter;

    private ItemList _deckList = null!;
    private Label _status = null!;
    private Label _classLabel = null!;
    private LineEdit _search = null!;
    private OptionButton _format = null!;
    private readonly List<Button> _costButtons = new();
    private GridContainer _grid = null!;
    private Label _pageLabel = null!;
    private LineEdit _nameEdit = null!;
    private Label _heroLabel = null!;
    private VBoxContainer _rows = null!;
    private Label _count = null!;
    private RichTextLabel _problems = null!;
    private LineEdit _codeOut = null!;
    private Control _preview = null!;
    private ConfirmationDialog _importDialog = null!;
    private TextEdit _importText = null!;
    private Label _importInfo = null!;
    private PopupMenu _newDeckMenu = null!;
    private ConfirmationDialog _discardDialog = null!;
    private Action? _afterDiscard;

    private static readonly CardClass[] Classes =
    {
        CardClass.Druid, CardClass.Hunter, CardClass.Mage, CardClass.Paladin, CardClass.Priest,
        CardClass.Rogue, CardClass.Shaman, CardClass.Warlock, CardClass.Warrior,
    };

    private GameFormat? Format => _format.Selected < GameFormat.BuiltIn.Count ? GameFormat.BuiltIn[_format.Selected] : null;

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(new ColorRect { Color = Palette.Background, Size = new Vector2(4000, 3000), MouseFilter = MouseFilterEnum.Ignore });

        var margin = new MarginContainer();
        margin.SetAnchorsPreset(LayoutPreset.FullRect);
        foreach (var side in new[] { "left", "right", "top", "bottom" })
            margin.AddThemeConstantOverride($"margin_{side}", 20);
        AddChild(margin);

        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 18);
        margin.AddChild(columns);

        BuildDeckColumn(columns);
        BuildCollectionColumn(columns);
        BuildCurrentDeckColumn(columns);
        BuildDialogs();

        _preview = new Control { MouseFilter = MouseFilterEnum.Ignore, Visible = false, ZIndex = 10 };
        AddChild(_preview);

        LoadData();
        Dev.DevDriver.Install(this);
    }

    #region Layout

    private void BuildDeckColumn(HBoxContainer parent)
    {
        var column = Panel(parent, 300);
        column.AddChild(Palette.MakeLabel("Мои колоды", 24, Palette.Selected, Palette.Bold));

        _deckList = new ItemList { SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 300) };
        _deckList.AddThemeFontSizeOverride("font_size", 17);
        _deckList.ItemSelected += index => AskToDiscard(() => OpenSaved(_visibleSaved[(int)index]), () => SelectInList());
        column.AddChild(_deckList);

        var newDeck = Palette.MakeButton("Новая колода…", 18);
        newDeck.Pressed += () => _newDeckMenu.Popup(new Rect2I((Vector2I)newDeck.GlobalPosition + new Vector2I(0, 44), new Vector2I(260, 0)));
        column.AddChild(newDeck);

        var import = Palette.MakeButton("Вставить код колоды…", 18);
        import.Pressed += () =>
        {
            _importText.Text = "";
            _importInfo.Text = "";
            _importDialog.PopupCentered(new Vector2I(820, 380));
        };
        column.AddChild(import);

        var delete = Palette.MakeButton("Удалить колоду", 18);
        delete.Pressed += DeleteSelected;
        column.AddChild(delete);

        column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 20) });
        var back = Palette.MakeButton("← В меню", 18);
        back.Pressed += () => AskToDiscard(() => GetTree().ChangeSceneToFile("res://scenes/menu.tscn"));
        column.AddChild(back);

        _status = Palette.MakeLabel("", 15, Palette.TextDim, Palette.Condensed);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_status);
    }

    private void BuildCollectionColumn(HBoxContainer parent)
    {
        var column = Panel(parent, 0);
        column.GetParent<Control>().SizeFlagsHorizontal = SizeFlags.ExpandFill;

        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 10);
        column.AddChild(top);
        _classLabel = Palette.MakeLabel("Карты", 24, Palette.Selected, Palette.Bold);
        _classLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        top.AddChild(_classLabel);
        top.AddChild(Palette.MakeLabel("Формат:", 16));
        _format = new OptionButton();
        foreach (var format in GameFormat.BuiltIn)
            _format.AddItem(format.Name);
        _format.AddItem("Без ограничений");
        _format.ItemSelected += _ => AskToDiscard(() =>
        {
            _loadedFormatIndex = _format.Selected;
            Settings.Update(c => c.SetValue("decks", "format", _format.Selected));
            // Each format has the cards of its own build and patch.
            if (_cards is null)
            {
                LoadData(); // the first format with data: open the decks now
                return;
            }

            if (!ReloadCards())
            {
                _cards = null;
                ClearUnavailableFormat();
                RefreshDeckList();
                return;
            }
            _selected = -1;
            RefreshDeckList();
            if (_visibleSaved.Count > 0) OpenSaved(_visibleSaved[0]);
            else NewDeck(CardClass.Mage);
            RefreshPool();
            RefreshDeck();
        }, () => _format.Select(_loadedFormatIndex));
        top.AddChild(_format);

        var filters = new HBoxContainer();
        filters.AddThemeConstantOverride("separation", 6);
        column.AddChild(filters);
        _search = new LineEdit { PlaceholderText = "Поиск по названию и тексту", CustomMinimumSize = new Vector2(320, 0) };
        _search.TextChanged += _ =>
        {
            _page = 0;
            RefreshPool();
        };
        filters.AddChild(_search);
        filters.AddChild(new Control { CustomMinimumSize = new Vector2(16, 0) });
        foreach (var (label, cost) in new (string, int?)[] { ("Все", null), ("0", 0), ("1", 1), ("2", 2), ("3", 3), ("4", 4), ("5", 5), ("6", 6), ("7+", 7) })
        {
            var button = Palette.MakeButton(label, 16);
            button.ToggleMode = true;
            button.CustomMinimumSize = new Vector2(46, 0);
            button.ButtonPressed = cost is null;
            button.Pressed += () =>
            {
                _costFilter = cost;
                _page = 0;
                foreach (var other in _costButtons)
                    other.ButtonPressed = other == button;
                RefreshPool();
            };
            _costButtons.Add(button);
            filters.AddChild(button);
        }

        var pageRow = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        pageRow.AddThemeConstantOverride("separation", 10);
        column.AddChild(pageRow);

        var previous = Palette.MakeButton("◀", 30);
        previous.CustomMinimumSize = new Vector2(56, 0);
        previous.Pressed += () => TurnPage(-1);
        pageRow.AddChild(previous);

        var center = new CenterContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        pageRow.AddChild(center);
        _grid = new GridContainer { Columns = Columns };
        _grid.AddThemeConstantOverride("h_separation", 14);
        _grid.AddThemeConstantOverride("v_separation", 14);
        center.AddChild(_grid);

        var next = Palette.MakeButton("▶", 30);
        next.CustomMinimumSize = new Vector2(56, 0);
        next.Pressed += () => TurnPage(1);
        pageRow.AddChild(next);

        _pageLabel = Palette.MakeLabel("", 16, Palette.TextDim, Palette.Condensed, HorizontalAlignment.Center);
        column.AddChild(_pageLabel);
        column.AddChild(Palette.MakeLabel("Клик по карте — добавить в колоду; клик по строке в колоде — убрать. Колёсико листает страницы.",
            14, Palette.TextDim, Palette.Condensed, HorizontalAlignment.Center));
    }

    private void BuildCurrentDeckColumn(HBoxContainer parent)
    {
        var column = Panel(parent, 380);

        _nameEdit = new LineEdit { PlaceholderText = "Название колоды" };
        _nameEdit.AddThemeFontSizeOverride("font_size", 20);
        _nameEdit.TextChanged += text =>
        {
            _name = text;
            _dirty = true;
        };
        column.AddChild(_nameEdit);

        _heroLabel = Palette.MakeLabel("", 18, Palette.TextDim, Palette.Condensed);
        column.AddChild(_heroLabel);

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        column.AddChild(scroll);
        _rows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", 3);
        scroll.AddChild(_rows);

        _count = Palette.MakeLabel("", 20, Palette.Text, Palette.Bold, HorizontalAlignment.Center);
        column.AddChild(_count);

        _problems = new RichTextLabel { BbcodeEnabled = true, FitContent = true, CustomMinimumSize = new Vector2(0, 20), ScrollActive = false };
        _problems.AddThemeColorOverride("default_color", Palette.Error);
        _problems.AddThemeFontSizeOverride("normal_font_size", 14);
        column.AddChild(_problems);

        var save = Palette.MakeButton("Сохранить", 20);
        save.Pressed += Save;
        column.AddChild(save);

        var codeRow = new HBoxContainer();
        column.AddChild(codeRow);
        _codeOut = new LineEdit { Editable = false, SizeFlagsHorizontal = SizeFlags.ExpandFill, PlaceholderText = "код колоды" };
        _codeOut.AddThemeFontSizeOverride("font_size", 12);
        codeRow.AddChild(_codeOut);
        var copy = Palette.MakeButton("Копировать", 16);
        copy.Pressed += () =>
        {
            if (_codeOut.Text.Length == 0)
                return;
            DisplayServer.ClipboardSet(_codeOut.Text);
            _status.Text = "Код колоды скопирован.";
        };
        codeRow.AddChild(copy);
    }

    private void BuildDialogs()
    {
        _importDialog = new ConfirmationDialog { Title = "Вставить код колоды", OkButtonText = "Открыть", CancelButtonText = "Отмена" };
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 8);
        _importText = new TextEdit
        {
            PlaceholderText = "Код колоды или весь список из игры (### Название, # ...). Подходят коды из нынешнего Hearthstone и коды с опечатками.",
            WrapMode = TextEdit.LineWrappingMode.Boundary,
            CustomMinimumSize = new Vector2(780, 260),
        };
        box.AddChild(_importText);
        _importInfo = Palette.MakeLabel("", 15, Palette.Error, Palette.Condensed);
        _importInfo.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _importInfo.CustomMinimumSize = new Vector2(780, 0);
        box.AddChild(_importInfo);
        _importDialog.AddChild(box);
        _importDialog.GetOkButton().Pressed += () => Callable.From(Import).CallDeferred();
        _importDialog.DialogHideOnOk = false;
        AddChild(_importDialog);

        _newDeckMenu = new PopupMenu();
        for (var i = 0; i < Classes.Length; i++)
            _newDeckMenu.AddItem(Texts.ClassName(Classes[i]), i);
        _newDeckMenu.IdPressed += id => AskToDiscard(() => NewDeck(Classes[id]));
        AddChild(_newDeckMenu);

        _discardDialog = new ConfirmationDialog
        {
            Title = "Несохранённые изменения",
            DialogText = "В колоде есть несохранённые изменения. Выбросить их?",
            OkButtonText = "Выбросить",
            CancelButtonText = "Остаться",
        };
        _discardDialog.Confirmed += () =>
        {
            _dirty = false;
            _afterDiscard?.Invoke();
        };
        _discardDialog.Canceled += SelectInList;
        AddChild(_discardDialog);
    }

    private static VBoxContainer Panel(HBoxContainer parent, float width)
    {
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(width, 0) };
        panel.AddThemeStyleboxOverride("panel", Palette.Box(Palette.PanelBg, Palette.TableLine, 2, 14));
        parent.AddChild(panel);
        var margin = new MarginContainer();
        foreach (var side in new[] { "left", "right", "top", "bottom" })
            margin.AddThemeConstantOverride($"margin_{side}", 14);
        panel.AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        margin.AddChild(column);
        return column;
    }

    #endregion

    #region Data

    private void LoadData()
    {
        _format.Select(Math.Clamp(Settings.Load().GetValue("decks", "format", 0).AsInt32(), 0, _format.ItemCount - 1));

        _loadedFormatIndex = _format.Selected;
        _cards = CardDataStore.TryLoad(Format, out var error);
        _saved = DeckStore.Load();
        RefreshDeckList();
        if (_cards is null)
        {
            ClearUnavailableFormat();
            _status.Text = error ?? "Нет данных карт. Выберите или скачайте их в главном меню.";
            return;
        }

        _status.Text = "";
        if (_visibleSaved.Count > 0)
            OpenSaved(_visibleSaved[0]);
        else
            NewDeck(CardClass.Mage);
    }

    private void ClearUnavailableFormat()
    {
        _selected = -1;
        _hero = null;
        _deck.Clear();
        _pool.Clear();
        _dirty = false;
        RefreshDeck();
        RenderPage();
    }

    /// <summary>
    /// Loads the cards of the chosen format; the deck being edited keeps its cards, now as printed
    /// in that format's build. False (with the reason shown) if its data isn't there.
    /// </summary>
    private bool ReloadCards()
    {
        if (CardDataStore.TryLoad(Format, out var error) is not { } cards)
        {
            _status.Text = error ?? "";
            return false;
        }

        _cards = cards;
        if (_hero is not null && cards.TryGet(_hero.Id, out var hero))
            _hero = hero;
        for (var i = 0; i < _deck.Count; i++)
        {
            if (cards.TryGet(_deck[i].Id, out var card))
                _deck[i] = card;
        }

        return true;
    }

    private void RefreshDeckList()
    {
        _deckList.Clear();
        _visibleSaved = Enumerable.Range(0, _saved.Count)
            .Where(i => DeckStore.MatchesFormat(_saved[i], Format, _cards)).ToList();
        foreach (var index in _visibleSaved)
            _deckList.AddItem(_saved[index].Name);
        SelectInList();
    }

    private void SelectInList()
    {
        if (_visibleSaved.IndexOf(_selected) is var index && index >= 0)
            _deckList.Select(index);
        else
            _deckList.DeselectAll();
    }

    private void OpenSaved(int index)
    {
        if (_cards is null || index < 0 || index >= _saved.Count)
            return;

        try
        {
            var import = DeckImport.Read(_saved[index].Code, _cards, "");
            Load(import.Setup.Hero, import.Setup.Deck, _saved[index].Name);
            _selected = index;
            _status.Text = "";
        }
        catch (Exception e) when (e is ArgumentException or FormatException)
        {
            _status.Text = $"Колоду «{_saved[index].Name}» не прочитать: {Texts.Error(e.Message)}";
            _selected = index;
        }

        SelectInList();
    }

    private void NewDeck(CardClass heroClass)
    {
        if (_cards is null)
            return;
        if (RandomDeck.HeroFor(_cards, heroClass) is not { } hero)
        {
            _status.Text = $"Нет героя класса «{Texts.ClassName(heroClass)}» в данных карт.";
            return;
        }

        Load(hero, Array.Empty<CardDefinition>(), $"Новая колода: {Texts.ClassName(heroClass)}");
        _selected = -1;
        _dirty = true;
        SelectInList();
    }

    private void Load(CardDefinition hero, IEnumerable<CardDefinition> cards, string name)
    {
        _hero = hero;
        _deck.Clear();
        _deck.AddRange(cards);
        _name = name;
        _nameEdit.Text = name;
        _dirty = false;
        _page = 0;
        RefreshPool();
        RefreshDeck();
    }

    private void Import()
    {
        if (_cards is null)
            return;

        try
        {
            var import = DeckImport.Read(_importText.Text, _cards, "");
            var name = DeckNameFromText(_importText.Text) ?? $"{Texts.ClassName(import.Setup.Hero.Class)} (из кода)";
            AskToDiscard(() =>
            {
                Load(import.Setup.Hero, import.Setup.Deck, name);
                _selected = -1;
                _dirty = true;
                SelectInList();
                _status.Text = DeckPicker.DescribeImport(import) + " Нажмите «Сохранить», чтобы оставить колоду.";
            });
            _importDialog.Hide();
        }
        catch (Exception e) when (e is ArgumentException or FormatException)
        {
            _importInfo.Text = Texts.Error(e.Message);
        }
    }

    /// <summary>"### Name" from a deck list copied from the game.</summary>
    private static string? DeckNameFromText(string text) =>
        text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("###", StringComparison.Ordinal)) is { } line
            ? line.TrimStart('#').Trim() is { Length: > 0 } name ? name : null
            : null;

    private void Save()
    {
        if (_hero is null)
            return;

        var name = _name.Trim().Length > 0 ? _name.Trim() : "Без названия";
        var code = DeckCode.FromSetup(new PlayerSetup { Name = "", Hero = _hero, Deck = _deck.ToList() });
        var deck = new SavedDeck(name, code, Format?.Id ?? "none");
        if (_selected >= 0 && _selected < _saved.Count)
            _saved[_selected] = deck;
        else
        {
            _saved.Add(deck);
            _selected = _saved.Count - 1;
        }

        DeckStore.Save(_saved);
        _dirty = false;
        RefreshDeckList();
        var complete = _deck.Count == DeckRules.DeckSize || _deck.Count == 1 && _deck[0].StartingDeckPool is not null;
        _status.Text = complete ? $"Колода «{name}» сохранена." : $"Колода «{name}» сохранена (пока {_deck.Count} из 30 карт).";
    }

    private void DeleteSelected()
    {
        if (_selected < 0 || _selected >= _saved.Count)
            return;

        var name = _saved[_selected].Name;
        _saved.RemoveAt(_selected);
        DeckStore.Save(_saved);
        _selected = -1;
        RefreshDeckList();
        _status.Text = $"Колода «{name}» удалена.";
        if (_visibleSaved.Count > 0)
            OpenSaved(_visibleSaved[0]);
        else if (_hero is not null)
            NewDeck(_hero.Class);
    }

    /// <summary>Runs the action now, or after the player agrees to throw away unsaved changes.</summary>
    private void AskToDiscard(Action action, Action? onCancel = null)
    {
        if (!_dirty || _deck.Count == 0)
        {
            action();
            return;
        }

        _afterDiscard = action;
        _discardDialog.PopupCentered();
        if (onCancel is not null)
            onCancel();
    }

    #endregion

    #region Collection

    private void RefreshPool()
    {
        if (_cards is null || _hero is null)
            return;

        var heroClass = _hero.Class;
        var format = Format;
        var search = _search.Text.Trim();
        _classLabel.Text = $"Карты: {Texts.ClassName(heroClass)} и нейтральные";
        _pool = _cards.All
            .Where(DeckRules.IsDeckable)
            .Where(c => c.IsImplemented && c.IsUsableBy(heroClass))
            .Where(c => format is null || format.Allows(c))
            .Where(c => _costFilter is not { } cost || (cost >= 7 ? c.Cost >= 7 : c.Cost == cost))
            .Where(c => search.Length == 0
                        || c.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                        || c.Text.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c.Class == CardClass.Neutral ? 1 : 0)
            .ThenBy(c => c.Cost)
            .ThenBy(c => c.Name, StringComparer.CurrentCulture)
            .ToList();
        _page = Math.Clamp(_page, 0, Math.Max(0, (_pool.Count - 1) / PageSize));
        RenderPage();
    }

    private void TurnPage(int delta)
    {
        var pages = Math.Max(1, (_pool.Count + PageSize - 1) / PageSize);
        _page = Math.Clamp(_page + delta, 0, pages - 1);
        RenderPage();
    }

    public override void _GuiInput(InputEvent input) => HandleWheel(input);

    private void HandleWheel(InputEvent input)
    {
        if (input is InputEventMouseButton { Pressed: true } wheel)
        {
            if (wheel.ButtonIndex == MouseButton.WheelDown)
                TurnPage(1);
            else if (wheel.ButtonIndex == MouseButton.WheelUp)
                TurnPage(-1);
        }
    }

    private void RenderPage()
    {
        foreach (var child in _grid.GetChildren())
            child.QueueFree();

        var pages = Math.Max(1, (_pool.Count + PageSize - 1) / PageSize);
        _pageLabel.Text = _pool.Count == 0 ? "Ничего не найдено." : $"Страница {_page + 1} из {pages} · карт: {_pool.Count}";

        foreach (var card in _pool.Skip(_page * PageSize).Take(PageSize))
        {
            var holder = new Control { CustomMinimumSize = CardFace.BaseSize * CardScale, MouseFilter = MouseFilterEnum.Stop };
            var face = CardFace.Create(CardInfo.From(card), CardScale);
            holder.AddChild(face);

            var inDeck = _deck.Count(c => c.Id == card.Id);
            var limit = Limit(card);
            if (inDeck > 0)
            {
                face.Modulate = inDeck >= limit ? new Color(1, 1, 1, 0.45f) : Colors.White;
                holder.AddChild(Palette.Badge($"{inDeck}/{limit}", new Color("2a2520"), new Vector2(holder.CustomMinimumSize.X - 30, 30), 48, 16, Palette.Selected));
            }

            holder.GuiInput += input =>
            {
                if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                    AddCard(card);
                else if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
                    RemoveCard(card);
                else
                    HandleWheel(input);
            };
            _grid.AddChild(holder);
        }
    }

    private static int Limit(CardDefinition card) => card.Rarity == Rarity.Legendary ? 1 : 2;

    private void AddCard(CardDefinition card)
    {
        if (card.StartingDeckPool is not null || _deck.Any(c => c.StartingDeckPool is not null))
            _deck.Clear();
        if (_deck.Count >= DeckRules.DeckSize)
        {
            _status.Text = "В колоде уже 30 карт.";
            return;
        }

        if (_deck.Count(c => c.Id == card.Id) >= Limit(card))
        {
            _status.Text = card.Rarity == Rarity.Legendary ? "Легендарная карта — только одна копия." : "Не больше двух копий.";
            return;
        }

        _deck.Add(card);
        _dirty = true;
        _status.Text = "";
        RefreshDeck();
        RenderPage();
    }

    private void RemoveCard(CardDefinition card)
    {
        var index = _deck.FindLastIndex(c => c.Id == card.Id);
        if (index < 0)
            return;
        _deck.RemoveAt(index);
        _dirty = true;
        RefreshDeck();
        RenderPage();
    }

    #endregion

    #region Current deck

    private void RefreshDeck()
    {
        foreach (var child in _rows.GetChildren())
            child.QueueFree();
        HidePreview();

        if (_hero is null)
        {
            _heroLabel.Text = "Герой не выбран";
            _count.Text = "0 / 30";
            return;
        }

        _heroLabel.Text = $"Герой: {_hero.Name} ({Texts.ClassName(_hero.Class)})";
        foreach (var group in _deck.GroupBy(c => c.Id).Select(g => (Card: g.First(), Count: g.Count()))
                     .OrderBy(g => g.Card.Cost).ThenBy(g => g.Card.Name, StringComparer.CurrentCulture))
        {
            _rows.AddChild(DeckRow(group.Card, group.Count));
        }

        var total = _deck.Count;
        var required = total == 1 && _deck[0].StartingDeckPool is not null ? 1 : DeckRules.DeckSize;
        _count.Text = $"{total} / {required}";
        _count.AddThemeColorOverride("font_color", total == required ? Palette.Buffed : Palette.Text);

        var problems = DeckRules.Validate(_hero, _deck, Format)
            .Where(p => !p.StartsWith("A deck needs", StringComparison.Ordinal))
            .Select(Texts.Error)
            .Distinct()
            .Take(6)
            .ToList();
        _problems.Text = Texts.Escape(string.Join("\n", problems));
        _codeOut.Text = _deck.Count > 0 ? DeckCode.FromSetup(new PlayerSetup { Name = "", Hero = _hero, Deck = _deck.ToList() }) : "";
    }

    private Control DeckRow(CardDefinition card, int count)
    {
        var row = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, CustomMinimumSize = new Vector2(0, 34) };
        var style = Palette.Box(Palette.ClassColor(card.Class).Darkened(0.45f), Palette.RarityColor(card.Rarity).Darkened(0.2f), 1, 6);
        row.AddThemeStyleboxOverride("panel", style);

        // The card's strip on the right, fading into the row, like deck lists in the game.
        var tileLayer = new Control { MouseFilter = MouseFilterEnum.Ignore, ClipContents = true };
        row.AddChild(tileLayer);
        var tile = new Control { MouseFilter = MouseFilterEnum.Ignore };
        tile.SetAnchorsAndOffsetsPreset(LayoutPreset.RightWide);
        tile.OffsetLeft = -170;
        tileLayer.AddChild(tile);
        CardArt.Show(tile, card.Id, ArtKind.Tile);
        var fadeColor = Palette.ClassColor(card.Class).Darkened(0.45f);
        var fade = new TextureRect
        {
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Texture = new GradientTexture2D
            {
                Gradient = new Gradient { Colors = new[] { fadeColor, new Color(fadeColor, 0) }, Offsets = new[] { 0f, 1f } },
                Width = 64,
                Height = 4,
            },
        };
        fade.SetAnchorsAndOffsetsPreset(LayoutPreset.RightWide);
        fade.OffsetLeft = -170;
        fade.OffsetRight = -100;
        tileLayer.AddChild(fade);

        var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        line.AddThemeConstantOverride("separation", 8);
        row.AddChild(line);

        var cost = Palette.MakeLabel(card.Cost.ToString(), 18, Colors.White, Palette.Bold, HorizontalAlignment.Center, outline: 3);
        cost.CustomMinimumSize = new Vector2(34, 0);
        var costBox = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        costBox.AddThemeStyleboxOverride("panel", Palette.Box(Palette.Mana, Colors.Black, 1, 6));
        costBox.AddChild(cost);
        line.AddChild(costBox);

        var name = Palette.MakeLabel(card.Name, 16, Palette.Text, Palette.CondensedBold, outline: 2);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        name.ClipText = true;
        line.AddChild(name);
        if (count > 1 || card.Rarity == Rarity.Legendary)
            line.AddChild(Palette.MakeLabel(card.Rarity == Rarity.Legendary ? "★" : $"×{count}", 17, Palette.Selected, Palette.Bold, outline: 2));

        row.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right })
                RemoveCard(card);
        };
        row.MouseEntered += () => ShowPreview(card, row);
        row.MouseExited += HidePreview;
        return row;
    }

    private void ShowPreview(CardDefinition card, Control row)
    {
        foreach (var child in _preview.GetChildren())
            child.QueueFree();
        var face = CardFace.Create(CardInfo.From(card), 1.3f);
        _preview.AddChild(face);
        var size = CardFace.BaseSize * 1.3f;
        var y = Math.Clamp(row.GlobalPosition.Y - size.Y / 2, 10, GetViewportRect().Size.Y - size.Y - 10);
        _preview.Position = new Vector2(row.GlobalPosition.X - size.X - 30, y);
        _preview.Visible = true;
    }

    private void HidePreview() => _preview.Visible = false;

    #endregion
}
