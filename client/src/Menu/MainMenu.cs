using BrewStone.Client.Dev;
using BrewStone.Client.Match;
using BrewStone.Client.Ui;
using BrewStone.Engine;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;
using Godot;

namespace BrewStone.Client.Menu;

/// <summary>Start screen: card data, decks, game mode and debug options. Settings are remembered.</summary>
public partial class MainMenu : Control
{
    private LineEdit _dataPath = null!;
    private Label _dataStatus = null!;
    private Button _download = null!;
    private Button _downloadArt = null!;
    private Label _artStatus = null!;
    private OptionButton _format = null!;
    private OptionButton _mode = null!;
    private readonly PlayerPanel[] _players = new PlayerPanel[2];
    private LineEdit _seed = null!;
    private CheckBox _cheats = null!;
    private CheckBox _reveal = null!;
    private CheckBox _handoff = null!;
    private RichTextLabel _errors = null!;
    private FileDialog _fileDialog = null!;
    private FormatsDialog _formatsDialog = null!;
    private bool _bothBots;

    private sealed class PlayerPanel
    {
        public required LineEdit Name { get; init; }

        public required DeckPicker Deck { get; init; }

        public required Label Title { get; init; }
    }

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(new ColorRect { Color = Palette.Background, Size = new Vector2(4000, 3000), MouseFilter = MouseFilterEnum.Ignore });

        var panel = new PanelContainer { Position = new Vector2(360, 30), Size = new Vector2(1200, 1020) };
        panel.AddThemeStyleboxOverride("panel", Palette.Box(Palette.PanelBg, Palette.TableLine, 2, 16));
        AddChild(panel);

        var margin = new MarginContainer();
        foreach (var side in new[] { "left", "right", "top", "bottom" })
            margin.AddThemeConstantOverride($"margin_{side}", 28);
        panel.AddChild(margin);

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 12);
        margin.AddChild(column);

        column.AddChild(Palette.MakeLabel("BrewStone", 48, Palette.Selected, Palette.Bold, HorizontalAlignment.Center, outline: 6));
        column.AddChild(Palette.MakeLabel("Локальная партия: вдвоём за одним компьютером или против бота", 18, Palette.TextDim,
            Palette.Condensed, HorizontalAlignment.Center));
        var links = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        links.AddThemeConstantOverride("separation", 16);
        column.AddChild(links);
        var deckEditor = Palette.MakeButton("Колоды", 20);
        deckEditor.CustomMinimumSize = new Vector2(260, 44);
        deckEditor.Pressed += () =>
        {
            SaveSettings();
            GetTree().ChangeSceneToFile("res://scenes/decks.tscn");
        };
        links.AddChild(deckEditor);
        var formats = Palette.MakeButton("Форматы", 20);
        formats.CustomMinimumSize = new Vector2(260, 44);
        formats.TooltipText = "Все форматы: какие данные карт уже скачаны, скачать недостающие и картинки.";
        formats.Pressed += () => _formatsDialog.PopupCentered();
        links.AddChild(formats);
        var network = Palette.MakeButton("Сетевая игра →", 20);
        network.CustomMinimumSize = new Vector2(260, 44);
        network.Pressed += () =>
        {
            SaveSettings();
            GetTree().ChangeSceneToFile("res://scenes/lobby.tscn");
        };
        links.AddChild(network);

        // Card data.
        column.AddChild(Section("Данные карт"));
        var dataRow = Row(column);
        _dataPath = new LineEdit { SizeFlagsHorizontal = SizeFlags.ExpandFill, PlaceholderText = "Файл с данными карт билда формата (hsjson-<билд>-ruRU.json)" };
        _dataPath.TextChanged += _ => UpdateDataStatus();
        dataRow.AddChild(_dataPath);
        var browse = Palette.MakeButton("Обзор…", 16);
        browse.Pressed += () => _fileDialog.PopupCentered(new Vector2I(1000, 700));
        dataRow.AddChild(browse);
        _download = Palette.MakeButton($"Скачать ({CardDataStore.DefaultBuild}, {CardDataStore.DefaultLocale})", 16); // text follows the format
        _download.Pressed += OnDownload;
        dataRow.AddChild(_download);
        _dataStatus = Palette.MakeLabel("", 15, Palette.TextDim, Palette.Condensed);
        _dataStatus.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_dataStatus);

        var artRow = Row(column);
        var showArt = new CheckBox { Text = "Арты карт", ButtonPressed = CardArt.Enabled };
        showArt.Toggled += on =>
        {
            CardArt.Enabled = on;
            CardArt.Reset();
        };
        artRow.AddChild(showArt);
        var downloadMissing = new CheckBox { Text = "Докачивать недостающие во время игры", ButtonPressed = CardArt.DownloadMissing };
        downloadMissing.Toggled += on =>
        {
            CardArt.DownloadMissing = on;
            CardArt.Reset();
        };
        artRow.AddChild(downloadMissing);
        _downloadArt = Palette.MakeButton("Скачать арты формата", 16);
        _downloadArt.Pressed += OnDownloadArt;
        artRow.AddChild(_downloadArt);
        _artStatus = Palette.MakeLabel("", 15, Palette.TextDim, Palette.Condensed);
        _artStatus.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_artStatus);
        UpdateArtStatus();

        var settingsRow = Row(column);
        settingsRow.AddChild(Palette.MakeLabel("Формат:", 16));
        _format = new OptionButton();
        foreach (var format in GameFormat.BuiltIn)
            _format.AddItem(format.Name);
        _format.AddItem("Без проверки колод");
        // Each format has the card data of its own build.
        _format.ItemSelected += _ => UseFormatData();
        settingsRow.AddChild(_format);
        settingsRow.AddChild(new Control { CustomMinimumSize = new Vector2(30, 0) });
        settingsRow.AddChild(Palette.MakeLabel("Режим:", 16));
        _mode = new OptionButton();
        _mode.AddItem("Против бота");
        _mode.AddItem("Вдвоём за одним компьютером");
        _mode.ItemSelected += _ => UpdateModeLabels();
        settingsRow.AddChild(_mode);

        // Decks.
        var decks = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        decks.AddThemeConstantOverride("separation", 24);
        column.AddChild(decks);
        _players[0] = PlayerBox(decks, "Игрок 1 (ходит первым)", "Игрок 1");
        _players[1] = PlayerBox(decks, "Игрок 2", "Игрок 2");

        // Options.
        column.AddChild(Section("Тестирование"));
        var options = Row(column);
        options.AddChild(Palette.MakeLabel("Seed:", 16));
        _seed = new LineEdit { PlaceholderText = "случайный", CustomMinimumSize = new Vector2(200, 0) };
        options.AddChild(_seed);
        _cheats = new CheckBox { Text = "Читы (панель отладки)", ButtonPressed = true };
        options.AddChild(_cheats);
        _reveal = new CheckBox { Text = "Показывать обе руки" };
        options.AddChild(_reveal);
        _handoff = new CheckBox { Text = "Экран передачи хода" };
        options.AddChild(_handoff);

        _errors = new RichTextLabel { BbcodeEnabled = true, FitContent = true, CustomMinimumSize = new Vector2(0, 30) };
        _errors.AddThemeColorOverride("default_color", Palette.Error);
        column.AddChild(_errors);

        var start = Palette.MakeButton("Начать партию", 26);
        start.CustomMinimumSize = new Vector2(320, 64);
        start.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        start.Pressed += OnStart;
        column.AddChild(start);

        _fileDialog = new FileDialog
        {
            FileMode = FileDialog.FileModeEnum.OpenFile,
            Access = FileDialog.AccessEnum.Filesystem,
            Filters = new[] { "*.json ; Данные карт" },
            Title = "Файл с данными карт",
        };
        _fileDialog.FileSelected += path =>
        {
            _dataPath.Text = path;
            foreach (var player in _players) player.Deck.ReloadSavedDecks();
            UpdateDataStatus();
        };
        AddChild(_fileDialog);

        _formatsDialog = new FormatsDialog();
        _formatsDialog.DataDownloaded += build =>
        {
            if (!IsInstanceValid(_dataPath))
                return;
            if (build == CardDataStore.BuildOf(SelectedFormat))
                _dataPath.Text = CardDataStore.PathFor(build);
            foreach (var player in _players) player.Deck.ReloadSavedDecks();
            UpdateDataStatus();
        };
        AddChild(_formatsDialog);

        LoadSettings();
        if (DevDriver.Get("format") is { } formatId)
            _format.Select(FormatIndex(formatId));
        if (!DevDriver.Has("data"))
            UseFormatData();
        ApplyCommandLine();
        _download.Text = $"Скачать ({CardDataStore.BuildOf(SelectedFormat)}, {CardDataStore.DefaultLocale})";
        UpdateModeLabels();
        foreach (var player in _players) player.Deck.ReloadSavedDecks();
        UpdateDataStatus();

        DevDriver.Install(this);
        if (DevDriver.Has("net"))
            Callable.From(() => GetTree().ChangeSceneToFile("res://scenes/lobby.tscn")).CallDeferred();
        else if (DevDriver.Has("quickstart"))
            Callable.From(OnStart).CallDeferred();
    }

    /// <summary>Settings given on the command line (see <see cref="DevDriver"/>).</summary>
    private void ApplyCommandLine()
    {
        if (DevDriver.Get("animations") is { } speed && Enum.TryParse<BrewStone.Client.Match.AnimationSpeed>(speed, true, out var parsed))
            BrewStone.Client.Match.MatchScreen.Speed = parsed;
        if (DevDriver.Get("data") is { } data)
            _dataPath.Text = data;
        if (DevDriver.Get("seed") is { } seed)
            _seed.Text = seed;
        if (DevDriver.Get("mode") is { } mode)
        {
            _bothBots = mode == "bots";
            _mode.Select(mode == "hotseat" ? 1 : 0);
        }

        for (var i = 0; i < 2; i++)
        {
            if (DevDriver.Get($"p{i + 1}") is { } deck)
                _players[i].Deck.SetFromText(deck);
        }
    }

    private static Label Section(string text) => Palette.MakeLabel(text, 22, Palette.Selected, Palette.Bold);

    private static HBoxContainer Row(Container parent)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        parent.AddChild(row);
        return row;
    }

    private PlayerPanel PlayerBox(Container parent, string title, string defaultName)
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 8);
        parent.AddChild(box);

        var titleLabel = Section(title);
        box.AddChild(titleLabel);
        var nameRow = Row(box);
        nameRow.AddChild(Palette.MakeLabel("Имя:", 16));
        var name = new LineEdit { Text = defaultName, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        nameRow.AddChild(name);

        var deck = new DeckPicker { Cards = LoadCardsQuietly, Format = () => SelectedFormat };
        box.AddChild(deck);

        var panel = new PlayerPanel { Name = name, Deck = deck, Title = titleLabel };
        return panel;
    }

    /// <summary>The position of a format in the list ("none" or an unknown id: no deck checks, the last item).</summary>
    internal static int FormatIndex(string formatId)
    {
        var index = GameFormat.BuiltIn.ToList().FindIndex(f => f.Id == formatId);
        return index >= 0 ? index : GameFormat.BuiltIn.Count;
    }

    /// <summary>The chosen format (null: no deck checks).</summary>
    private GameFormat? SelectedFormat =>
        _format.Selected >= 0 && _format.Selected < GameFormat.BuiltIn.Count ? GameFormat.BuiltIn[_format.Selected] : null;

    /// <summary>Points the data field at the chosen format's build (where «Скачать» puts it).</summary>
    private void UseFormatData()
    {
        var build = CardDataStore.BuildOf(SelectedFormat);
        if (SelectedFormat is not null || _dataPath.Text.Trim().Length == 0)
            _dataPath.Text = CardDataStore.PathFor(build);
        _download.Text = $"Скачать ({build}, {CardDataStore.DefaultLocale})";
        UpdateDataStatus();
        foreach (var player in _players) player.Deck.ReloadSavedDecks();
    }

    /// <summary>The chosen card data for checking deck codes, or null if it isn't there yet.</summary>
    private CardDatabase? LoadCardsQuietly()
    {
        var path = _dataPath?.Text.Trim();
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            return null;
        try
        {
            return CardDataStore.Load(path, SelectedFormat).Cards;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void UpdateModeLabels()
    {
        _players[1].Title.Text = _mode.Selected == 0 ? "Бот" : "Игрок 2";
        _handoff.Disabled = _mode.Selected == 0;
    }

    private void UpdateDataStatus()
    {
        var path = _dataPath.Text.Trim();
        if (path.Length == 0)
        {
            _dataStatus.Text = $"Данные карт не выбраны. Нажмите «Скачать» — файл сохранится в {CardDataStore.CacheDirectory}.";
            return;
        }

        var build = CardDataStore.BuildOf(SelectedFormat);
        _dataStatus.Text = File.Exists(path)
            ? $"Файл найден ({new FileInfo(path).Length / 1024} КБ). Данные © Blizzard Entertainment, хранятся только у вас."
            : $"Данных билда {build} для этого формата ещё нет. Нажмите «Скачать».";
    }

    private async void OnDownload()
    {
        _download.Disabled = true;
        _dataStatus.Text = "Скачиваю с HearthstoneJSON…";
        try
        {
            var (result, path) = await CardDataStore.DownloadAsync(CardDataStore.BuildOf(SelectedFormat));
            _dataPath.Text = path;
            UpdateDataStatus();
            _dataStatus.Text = $"Готово: {result.Converted} карт сохранено в {path}.";
            SaveSettings();
        }
        catch (Exception e)
        {
            _dataStatus.Text = $"Не удалось скачать: {e.Message}";
        }
        finally
        {
            _download.Disabled = false;
        }
    }

    private void UpdateArtStatus() =>
        _artStatus.Text = $"Скачано картинок карт: {CardArt.CachedCount}. Свои картинки — в {CardArt.CustomDirectory}";

    /// <summary>Downloads the pictures of every card of the chosen format (with tokens and heroes) in one go.</summary>
    private async void OnDownloadArt()
    {
        if (LoadCardsQuietly() is not { } cards)
        {
            _artStatus.Text = "Сначала выберите или скачайте данные карт.";
            return;
        }

        var format = SelectedFormat;
        var ids = cards.All
            .Where(c => format is null ? c.Collectible || c.IsImplemented : format.Sets.Contains(c.Set))
            .Select(c => c.Id)
            .ToList();

        _downloadArt.Disabled = true;
        _artStatus.Text = $"Скачиваю арты: 0 из {2 * ids.Count}…";
        var finished = false;
        try
        {
            var missing = await CardArt.DownloadAllAsync(ids, (done, total) =>
            {
                if (!finished && IsInstanceValid(_artStatus))
                    _artStatus.Text = $"Скачиваю арты: {done} из {total}…";
            });
            finished = true;
            if (IsInstanceValid(_artStatus))
            {
                _artStatus.Text = $"Готово: картинки есть у {CardArt.CachedCount} карт из {ids.Count} карт формата (вместе с токенами и силами героя). "
                                  + (missing.Art > 0 ? $"Для {missing.Art} служебных карт на сервере картинок нет — у них остаётся заглушка." : "");
            }
        }
        finally
        {
            if (IsInstanceValid(_downloadArt))
                _downloadArt.Disabled = false;
        }
    }

    private void OnStart()
    {
        _errors.Text = "";
        SaveSettings();

        var path = _dataPath.Text.Trim();
        if (!File.Exists(path))
        {
            ShowErrors("Сначала выберите или скачайте файл с данными карт.");
            return;
        }

        var format = SelectedFormat;
        CardDatabase cards;
        try
        {
            cards = CardDataStore.Load(path, format).Cards;
        }
        catch (Exception e)
        {
            ShowErrors($"Не удалось загрузить данные карт: {e.Message}");
            return;
        }

        var seed = ulong.TryParse(_seed.Text.Trim(), out var fixedSeed) ? fixedSeed : (ulong)Random.Shared.NextInt64();

        var problems = new List<string>();
        var setups = new PlayerSetup?[2];
        for (var i = 0; i < 2; i++)
        {
            var panel = _players[i];
            var name = panel.Name.Text.Trim().Length > 0 ? panel.Name.Text.Trim() : $"Игрок {i + 1}";
            var (setup, deckProblems) = panel.Deck.Value.TryBuild(cards, name, format, (int)((seed + (ulong)i) % int.MaxValue));
            if (setup is null)
                problems.Add($"{name}: колода не подходит:\n  " + string.Join("\n  ", deckProblems.Take(8).Select(Texts.Error)));
            else
                setups[i] = setup;
        }

        if (problems.Count > 0)
        {
            ShowErrors(string.Join("\n", problems));
            return;
        }

        MatchConfig.Current = new MatchConfig
        {
            Cards = cards,
            First = setups[0]!,
            Second = setups[1]!,
            Format = format,
            Seed = seed,
            VersusBot = _mode.Selected == 0,
            BothBots = _bothBots,
            AllowCheats = _cheats.ButtonPressed,
            RevealAll = _reveal.ButtonPressed,
            HandoffScreen = _mode.Selected == 1 && _handoff.ButtonPressed,
        };
        GetTree().ChangeSceneToFile("res://scenes/match.tscn");
    }

    private void ShowErrors(string text) => _errors.Text = Texts.Escape(text);

    private void LoadSettings()
    {
        var config = Settings.Load();
        _dataPath.Text = Settings.DataPath ?? "";

        if (!Settings.Exists)
        {
            _players[0].Deck.Value = new DeckSource("mage");
            _players[1].Deck.Value = new DeckSource("warlock");
            return;
        }

        _format.Select(Math.Clamp(config.GetValue("game", "format", 0).AsInt32(), 0, _format.ItemCount - 1));
        _mode.Select(Math.Clamp(config.GetValue("game", "mode", 0).AsInt32(), 0, 1));
        _seed.Text = config.GetValue("game", "seed", "").AsString();
        _cheats.ButtonPressed = config.GetValue("game", "cheats", true).AsBool();
        _reveal.ButtonPressed = config.GetValue("game", "reveal", false).AsBool();
        _handoff.ButtonPressed = config.GetValue("game", "handoff", false).AsBool();

        for (var i = 0; i < 2; i++)
        {
            var section = $"player{i + 1}";
            var panel = _players[i];
            panel.Name.Text = config.GetValue(section, "name", panel.Name.Text).AsString();
            panel.Deck.Value = new DeckSource(
                config.GetValue(section, "deck", DeckSource.CodeKey).AsString(),
                config.GetValue(section, "code", "").AsString());
        }
    }

    private void SaveSettings() => Settings.Update(config =>
    {
        config.SetValue("data", "path", _dataPath.Text.Trim());
        config.SetValue("game", "format", _format.Selected);
        config.SetValue("game", "mode", _mode.Selected);
        config.SetValue("game", "seed", _seed.Text.Trim());
        config.SetValue("game", "cheats", _cheats.ButtonPressed);
        config.SetValue("game", "reveal", _reveal.ButtonPressed);
        config.SetValue("game", "handoff", _handoff.ButtonPressed);
        for (var i = 0; i < 2; i++)
        {
            var section = $"player{i + 1}";
            config.SetValue(section, "name", _players[i].Name.Text.Trim());
            config.SetValue(section, "deck", _players[i].Deck.Value.Key);
            config.SetValue(section, "code", _players[i].Deck.Value.Code);
        }
    });
}
