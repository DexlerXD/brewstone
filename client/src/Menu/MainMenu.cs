using BrewStone.Client.Dev;
using BrewStone.Client.Match;
using BrewStone.Client.Ui;
using BrewStone.Engine;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Cards.Sets;
using BrewStone.Engine.Decks;
using Godot;

namespace BrewStone.Client.Menu;

/// <summary>Start screen: card data, decks, game mode and debug options. Settings are remembered.</summary>
public partial class MainMenu : Control
{
    private const string SettingsPath = "user://settings.cfg";

    /// <summary>A deck source in the deck picker.</summary>
    private sealed record DeckChoice(string Label, string Key);

    private static readonly DeckChoice[] DeckChoices = BuildDeckChoices();

    private LineEdit _dataPath = null!;
    private Label _dataStatus = null!;
    private Button _download = null!;
    private OptionButton _format = null!;
    private OptionButton _mode = null!;
    private readonly PlayerPanel[] _players = new PlayerPanel[2];
    private LineEdit _seed = null!;
    private CheckBox _cheats = null!;
    private CheckBox _reveal = null!;
    private CheckBox _handoff = null!;
    private RichTextLabel _errors = null!;
    private FileDialog _fileDialog = null!;
    private bool _bothBots;

    private sealed class PlayerPanel
    {
        public required LineEdit Name { get; init; }

        public required OptionButton Deck { get; init; }

        public required TextEdit Code { get; init; }

        public required Label Title { get; init; }

        public required Label About { get; init; }
    }

    private static void UpdateDeckControls(PlayerPanel panel)
    {
        var key = DeckChoices[panel.Deck.Selected].Key;
        panel.Code.Visible = key == "code";
        panel.About.Text = key switch
        {
            "code" => "",
            _ when key.StartsWith("random-", StringComparison.Ordinal) =>
                "30 случайных карт класса из уже реализованных (с учётом формата). Каждая новая партия — новая колода, «Заново» оставляет ту же.",
            _ => "Простая колода из базовых карт.",
        };
    }

    private static DeckChoice[] BuildDeckChoices()
    {
        var choices = new List<DeckChoice> { new("Код колоды", "code") };
        foreach (var heroClass in Enum.GetValues<CardClass>().Where(c => c != CardClass.Neutral))
            choices.Add(new DeckChoice($"Случайная: {Texts.ClassName(heroClass)}", $"random-{heroClass}"));
        choices.Add(new DeckChoice("Стартовая: Маг", "mage"));
        choices.Add(new DeckChoice("Стартовая: Чернокнижник", "warlock"));
        choices.Add(new DeckChoice("Стартовая: Воин", "warrior"));
        return choices.ToArray();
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

        // Card data.
        column.AddChild(Section("Данные карт"));
        var dataRow = Row(column);
        _dataPath = new LineEdit { SizeFlagsHorizontal = SizeFlags.ExpandFill, PlaceholderText = "Файл с данными карт (hsjson-22611-ruRU.json)" };
        _dataPath.TextChanged += _ => UpdateDataStatus();
        dataRow.AddChild(_dataPath);
        var browse = Palette.MakeButton("Обзор…", 16);
        browse.Pressed += () => _fileDialog.PopupCentered(new Vector2I(1000, 700));
        dataRow.AddChild(browse);
        _download = Palette.MakeButton($"Скачать ({CardDataStore.DefaultBuild}, {CardDataStore.DefaultLocale})", 16);
        _download.Pressed += OnDownload;
        dataRow.AddChild(_download);
        _dataStatus = Palette.MakeLabel("", 15, Palette.TextDim, Palette.Condensed);
        _dataStatus.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_dataStatus);

        var settingsRow = Row(column);
        settingsRow.AddChild(Palette.MakeLabel("Формат:", 16));
        _format = new OptionButton();
        foreach (var format in GameFormat.BuiltIn)
            _format.AddItem(format.Name);
        _format.AddItem("Без проверки колод");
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
            UpdateDataStatus();
        };
        AddChild(_fileDialog);

        LoadSettings();
        ApplyCommandLine();
        UpdateModeLabels();
        UpdateDataStatus();

        DevDriver.Install(this);
        if (DevDriver.Has("quickstart"))
            Callable.From(OnStart).CallDeferred();
    }

    /// <summary>Settings given on the command line (see <see cref="DevDriver"/>).</summary>
    private void ApplyCommandLine()
    {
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
            if (DevDriver.Get($"p{i + 1}") is not { } deck)
                continue;
            var index = Array.FindIndex(DeckChoices, c => c.Key.Equals(deck, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                _players[i].Deck.Select(index);
                UpdateDeckControls(_players[i]);
            }
            else
            {
                _players[i].Deck.Select(0);
                _players[i].Code.Text = deck;
                UpdateDeckControls(_players[i]);
            }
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

        var deck = new OptionButton();
        foreach (var choice in DeckChoices)
            deck.AddItem(choice.Label);
        box.AddChild(deck);

        var code = new TextEdit
        {
            PlaceholderText = "Вставьте код колоды (можно весь список из игры с ### и #)",
            WrapMode = TextEdit.LineWrappingMode.Boundary,
            CustomMinimumSize = new Vector2(0, 150),
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        box.AddChild(code);

        var about = Palette.MakeLabel("", 15, Palette.TextDim, Palette.Condensed);
        about.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(about);

        var panel = new PlayerPanel { Name = name, Deck = deck, Code = code, Title = titleLabel, About = about };
        deck.ItemSelected += _ => UpdateDeckControls(panel);
        return panel;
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

        _dataStatus.Text = File.Exists(path)
            ? $"Файл найден ({new FileInfo(path).Length / 1024} КБ). Данные © Blizzard Entertainment, хранятся только у вас."
            : "Файл не найден.";
    }

    private async void OnDownload()
    {
        _download.Disabled = true;
        _dataStatus.Text = "Скачиваю с HearthstoneJSON…";
        try
        {
            var (result, path) = await CardDataDownloader.DownloadAsync(
                CardDataStore.DefaultBuild, CardDataStore.DefaultLocale, CardDataStore.CacheDirectory);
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

        CardDatabase cards;
        try
        {
            cards = CardDataStore.Load(path).Cards;
        }
        catch (Exception e)
        {
            ShowErrors($"Не удалось загрузить данные карт: {e.Message}");
            return;
        }

        var format = _format.Selected < GameFormat.BuiltIn.Count ? GameFormat.BuiltIn[_format.Selected] : null;
        var seed = ulong.TryParse(_seed.Text.Trim(), out var fixedSeed) ? fixedSeed : (ulong)Random.Shared.NextInt64();

        var problems = new List<string>();
        var setups = new PlayerSetup?[2];
        for (var i = 0; i < 2; i++)
        {
            var panel = _players[i];
            var name = panel.Name.Text.Trim().Length > 0 ? panel.Name.Text.Trim() : $"Игрок {i + 1}";
            try
            {
                var setup = BuildDeck(DeckChoices[panel.Deck.Selected].Key, panel.Code.Text, name, cards, format, seed + (ulong)i);
                var deckProblems = DeckRules.Validate(setup.Hero, setup.Deck, format);
                if (deckProblems.Count > 0)
                    problems.Add($"{name}: колода не подходит:\n  " + string.Join("\n  ", deckProblems.Take(8).Select(Texts.Error)));
                else
                    setups[i] = setup;
            }
            catch (Exception e) when (e is ArgumentException or FormatException or KeyNotFoundException)
            {
                problems.Add($"{name}: {e.Message}");
            }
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

    private static PlayerSetup BuildDeck(string key, string code, string name, CardDatabase cards, GameFormat? format, ulong seed)
    {
        if (key.StartsWith("random-", StringComparison.Ordinal))
            return RandomDeck.Build(cards, Enum.Parse<CardClass>(key[7..]), name, format, (int)(seed % int.MaxValue));

        return key switch
        {
            "mage" => StarterDecks.Mage(name, cards),
            "warlock" => StarterDecks.Warlock(name, cards),
            "warrior" => StarterDecks.Warrior(name, cards),
            _ when code.Trim().Length == 0 => throw new ArgumentException("вставьте код колоды или выберите другую колоду."),
            _ => DeckCode.ToPlayerSetup(code, cards, name),
        };
    }

    private void ShowErrors(string text) => _errors.Text = Texts.Escape(text);

    private void LoadSettings()
    {
        var config = new ConfigFile();
        var loaded = config.Load(SettingsPath) == Error.Ok;

        var path = loaded ? config.GetValue("data", "path", "").AsString() : "";
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            path = CardDataStore.FindDefault() ?? path;
        _dataPath.Text = path;

        if (!loaded)
        {
            _players[0].Deck.Select(DeckIndex("random-Mage"));
            _players[1].Deck.Select(DeckIndex("random-Warlock"));
            UpdateDeckControls(_players[0]);
            UpdateDeckControls(_players[1]);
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
            panel.Deck.Select(DeckIndex(config.GetValue(section, "deck", "code").AsString()));
            panel.Code.Text = config.GetValue(section, "code", "").AsString();
            UpdateDeckControls(panel);
        }
    }

    private void SaveSettings()
    {
        var config = new ConfigFile();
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
            config.SetValue(section, "deck", DeckChoices[_players[i].Deck.Selected].Key);
            config.SetValue(section, "code", _players[i].Code.Text);
        }

        config.Save(SettingsPath);
    }

    private static int DeckIndex(string key) => Math.Max(0, Array.FindIndex(DeckChoices, c => c.Key == key));
}
