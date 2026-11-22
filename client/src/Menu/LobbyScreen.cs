using System.Net.NetworkInformation;
using System.Net.Sockets;
using BrewStone.Client.Dev;
using BrewStone.Client.Match;
using BrewStone.Client.Ui;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;
using BrewStone.Net;
using Godot;

namespace BrewStone.Client.Menu;

/// <summary>
/// Network play: host a game on this computer or connect to one, pick a deck, get ready.
/// The game starts when both players are ready; then the match screen takes over the connection.
/// </summary>
public partial class LobbyScreen : Control
{
    private LineEdit _name = null!;
    private DeckPicker _deck = null!;
    private LineEdit _port = null!;
    private OptionButton _format = null!;
    private CheckBox _cheats = null!;
    private CheckBox _showDecks = null!;
    private Button _host = null!;
    private LineEdit _address = null!;
    private Button _join = null!;
    private Label _addresses = null!;
    private RichTextLabel _status = null!;
    private Button _ready = null!;
    private Button _leave = null!;
    private OptionButton _lobbyFormat = null!;
    private Button _downloadData = null!;
    private string? _shownFormats;
    private bool _downloading;
    private Label _error = null!;

    private readonly List<string> _notices = new();
    private bool _connecting;
    private bool _deckDirty;
    private double _deckDirtyFor;
    private int? _deckSentForSeat;
    private bool _autoReady;
    private int _joinAttempts;

    private NetworkMatch? Net => NetworkMatch.Current;

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(new ColorRect { Color = Palette.Background, Size = new Vector2(4000, 3000), MouseFilter = MouseFilterEnum.Ignore });

        var panel = new PanelContainer { Position = new Vector2(260, 30), Size = new Vector2(1400, 1020) };
        panel.AddThemeStyleboxOverride("panel", Palette.Box(Palette.PanelBg, Palette.TableLine, 2, 16));
        AddChild(panel);
        var margin = new MarginContainer();
        foreach (var side in new[] { "left", "right", "top", "bottom" })
            margin.AddThemeConstantOverride($"margin_{side}", 28);
        panel.AddChild(margin);

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 12);
        margin.AddChild(column);

        column.AddChild(Palette.MakeLabel("Сетевая игра", 44, Palette.Selected, Palette.Bold, HorizontalAlignment.Center, outline: 6));

        var nameRow = Row(column);
        nameRow.AddChild(Palette.MakeLabel("Ваше имя:", 18));
        _name = new LineEdit { CustomMinimumSize = new Vector2(320, 0) };
        nameRow.AddChild(_name);

        var columns = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 32);
        column.AddChild(columns);

        // Left: the deck.
        var left = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        left.AddThemeConstantOverride("separation", 10);
        columns.AddChild(left);
        left.AddChild(Section("Ваша колода"));
        _deck = new DeckPicker { Cards = LoadCards, Format = () =>
            Net?.Client.Lobby is { } lobby ? KnownFormat(lobby.FormatId) : HostFormat };
        _deck.Changed += () =>
        {
            _deckDirty = true;
            _deckDirtyFor = 0;
        };
        left.AddChild(_deck);

        // Right: host / join / lobby.
        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", 10);
        columns.AddChild(right);

        right.AddChild(Section("Создать игру (вы — хост)"));
        var hostRow = Row(right);
        hostRow.AddChild(Palette.MakeLabel("Порт:", 16));
        _port = new LineEdit { Text = MatchServer.DefaultPort.ToString(), CustomMinimumSize = new Vector2(90, 0) };
        hostRow.AddChild(_port);
        hostRow.AddChild(Palette.MakeLabel("Формат вначале:", 16));
        _format = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var format in GameFormat.BuiltIn)
            _format.AddItem(format.Name);
        _format.AddItem("Без проверки колод");
        hostRow.AddChild(_format);
        var hostRow2 = Row(right);
        _cheats = new CheckBox { Text = "Читы для обоих" };
        hostRow2.AddChild(_cheats);
        _showDecks = new CheckBox
        {
            Text = "Открытые колоды",
            TooltipText = "Игроки видят колоды друг друга в лобби: класс и все карты. Без галочки видно только, что колода выбрана.",
        };
        hostRow2.AddChild(_showDecks);
        _host = Palette.MakeButton("Создать игру", 18);
        _host.Pressed += OnHost;
        hostRow2.AddChild(_host);
        _addresses = Palette.MakeLabel(LocalAddresses(), 14, Palette.TextDim, Palette.Condensed);
        _addresses.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        right.AddChild(_addresses);

        right.AddChild(Section("Подключиться"));
        var joinRow = Row(right);
        _address = new LineEdit
        {
            PlaceholderText = $"адрес:порт, например 192.168.1.5:{MatchServer.DefaultPort}",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        joinRow.AddChild(_address);
        _join = Palette.MakeButton("Подключиться", 18);
        _join.Pressed += OnJoin;
        joinRow.AddChild(_join);

        right.AddChild(Section("Лобби"));
        var formatRow = Row(right);
        formatRow.AddChild(Palette.MakeLabel("Формат партии:", 16));
        _lobbyFormat = new OptionButton
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = "Любой из игроков может выбрать формат из тех, что есть на сервере. Колоды проверяются заново.",
        };
        _lobbyFormat.ItemSelected += OnLobbyFormatSelected;
        formatRow.AddChild(_lobbyFormat);
        _downloadData = Palette.MakeButton("Скачать данные карт", 16);
        _downloadData.Pressed += OnDownloadLobbyData;
        formatRow.AddChild(_downloadData);
        _status = new RichTextLabel
        {
            BbcodeEnabled = true,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 220),
            ScrollFollowing = true,
        };
        _status.AddThemeFontSizeOverride("normal_font_size", 16);
        _status.AddThemeFontSizeOverride("bold_font_size", 16);
        right.AddChild(_status);
        var lobbyRow = Row(right);
        _ready = Palette.MakeButton("Готов", 20);
        _ready.CustomMinimumSize = new Vector2(200, 48);
        _ready.Pressed += OnReady;
        lobbyRow.AddChild(_ready);
        _leave = Palette.MakeButton("Отключиться", 18);
        _leave.Pressed += Disconnect;
        lobbyRow.AddChild(_leave);

        _error = Palette.MakeLabel("", 16, Palette.Error, Palette.Condensed);
        _error.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_error);

        var back = Palette.MakeButton("← В меню", 18);
        back.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        back.Pressed += () =>
        {
            Disconnect();
            GetTree().ChangeSceneToFile("res://scenes/menu.tscn");
        };
        column.AddChild(back);

        _format.ItemSelected += _ => _deck.ReloadSavedDecks();
        LoadSettings();
        ApplyCommandLine();
        UpdateControls();
    }

    private static Label Section(string text) => Palette.MakeLabel(text, 22, Palette.Selected, Palette.Bold);

    private static HBoxContainer Row(Container parent)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        parent.AddChild(row);
        return row;
    }

    public override void _Process(double delta)
    {
        if (Net is not { } net)
            return;

        net.Client.Poll();
        while (net.Client.TryGetNotice(out var notice))
            _notices.Add(notice);

        // A new seat (or a changed deck, after a pause in typing) sends the deck to the server.
        if (net.Client.Seat is { } seat && _deckSentForSeat != seat)
        {
            _deckSentForSeat = seat;
            _deckDirty = true;
            _deckDirtyFor = 1;
        }

        if (_deckDirty && net.Client.Seat is not null)
        {
            _deckDirtyFor += delta;
            if (_deckDirtyFor >= 0.5)
            {
                _deckDirty = false;
                net.Client.ChooseDeck(_deck.Value);
            }
        }

        if (_autoReady && MySeat is { Ready: false, HeroClass: not null, DeckProblems.Count: 0 } && !_deckDirty)
        {
            _autoReady = false;
            net.Client.SetReady(true);
        }

        if (net.Client.Match is not null && net.Client.Lobby?.InMatch == true)
        {
            StartMatch(net);
            return;
        }

        if (!net.Client.IsConnected)
        {
            _error.Text = net.Client.DisconnectReason ?? "Соединение закрыто.";
            net.Dispose();
        }

        UpdateControls();
    }

    private SeatInfo? MySeat =>
        Net?.Client is { Seat: { } seat, Lobby: { } lobby } ? lobby.Seats[seat] : null;

    private void UpdateControls()
    {
        var net = Net;
        var connected = net is not null;
        _host.Disabled = connected || _connecting;
        _join.Disabled = connected || _connecting;
        _port.Editable = !connected;
        _address.Editable = !connected;
        _name.Editable = !connected;
        _ready.Disabled = MySeat is not { HeroClass: not null, DeckProblems.Count: 0 };
        _ready.Text = MySeat?.Ready == true ? "Не готов" : "Готов";
        _leave.Disabled = !connected;
        UpdateLobbyFormats();

        var text = new System.Text.StringBuilder();
        if (_connecting)
            text.Append("Подключаюсь…\n");
        if (net?.Client is { } client)
        {
            var hosting = net.HostedServer is not null ? $"Вы хост, порт {net.HostedServer.Port}. " : "";
            text.Append($"[color=#b5a98f]{hosting}Сервер: {Texts.Escape(client.ServerName ?? client.Address)}[/color]\n");
            if (client.Lobby is { } lobby)
            {
                var options = (lobby.Cheats ? ", читы включены" : "") + (lobby.ShowDecks ? ", колоды открыты" : ", колоды скрыты");
                text.Append($"[color=#b5a98f]Формат: {Texts.Escape(lobby.FormatName)}{options}[/color]\n");
                if (LobbyBuild(lobby) is { } build && !CardDataStore.Has(build))
                {
                    text.Append($"[color=#ff7b6b]У вас нет данных карт билда {build} этого формата: без них карты в руке и на столе "
                                + "будут без текста и статов. Нажмите «Скачать данные карт».[/color]\n");
                }

                text.Append('\n');
                for (var i = 0; i < lobby.Seats.Count; i++)
                {
                    var seat = lobby.Seats[i];
                    if (seat.Name is null)
                    {
                        text.Append($"{i + 1}. [color=#b5a98f]ждём игрока…[/color]\n");
                        continue;
                    }

                    var you = i == client.Seat ? " (вы)" : "";
                    var state = !seat.Connected ? "[color=#ff7b6b]отключился[/color]"
                        : seat.Ready ? "[color=#6ee36a]✔ готов[/color]"
                        : seat.DeckProblems.Count > 0 ? "[color=#ff7b6b]колода не подходит[/color]"
                        : seat.DeckChosen ? "[color=#b5a98f]не готов[/color]"
                        : "[color=#b5a98f]выбирает колоду[/color]";
                    var deck = i != client.Seat && !lobby.ShowDecks
                        ? seat.DeckChosen ? "колода выбрана" : "колода не выбрана"
                        : DeckPicker.Describe(seat.Deck, seat.HeroClass);
                    text.Append($"{i + 1}. [b]{Texts.Escape(seat.Name)}[/b]{you} — {Texts.Escape(deck)} — {state}\n");
                    if (i != client.Seat && lobby.ShowDecks && seat.DeckCardIds is { Count: > 0 } ids)
                        text.Append($"   [color=#d8cdb4][font_size=14]{Texts.Escape(DeckContents(ids))}[/font_size][/color]\n");
                    if (i == client.Seat && seat.DeckProblems.Count > 0)
                    {
                        foreach (var problem in seat.DeckProblems.Take(6))
                            text.Append($"   [color=#ff7b6b]{Texts.Escape(Texts.Error(problem))}[/color]\n");
                    }
                }
            }
        }

        foreach (var notice in _notices.TakeLast(5))
            text.Append($"\n[color=#9fd8ff]{Texts.Escape(notice)}[/color]");

        var bbcode = text.ToString();
        if (_status.Text != bbcode)
            _status.Text = bbcode;
    }

    private async void OnHost()
    {
        _error.Text = "";
        SaveSettings();
        if (!int.TryParse(_port.Text.Trim(), out var port) || port is < 1 or > 65535)
        {
            _error.Text = "Порт — число от 1 до 65535.";
            return;
        }

        // Every format whose card data is on this computer; players choose among them in the lobby.
        var initial = HostFormat;
        var formats = new List<ServerFormat>();
        foreach (var format in GameFormat.BuiltIn.Cast<GameFormat?>().Append(null))
        {
            CardDatabase? cards;
            try
            {
                cards = format == initial && DevDriver.Get("data") is { } devData
                    ? CardDataStore.Load(devData, format).Cards
                    : CardDataStore.TryLoad(format, out _);
            }
            catch (Exception e)
            {
                GD.Print($"Format {format?.Id ?? ServerFormat.NoFormatId} left out: {e.Message}");
                cards = null;
            }

            if (cards is not null)
                formats.Add(new ServerFormat(format, cards));
        }

        if (formats.All(f => f.Format != initial))
        {
            _error.Text = $"Чтобы создать игру в формате «{initial?.Name ?? "Без проверки колод"}», нужны данные карт билда "
                          + $"{CardDataStore.BuildOf(initial)}: скачайте их в главном меню (выберите этот формат и нажмите «Скачать»).";
            return;
        }

        MatchServer server;
        try
        {
            server = new MatchServer(new MatchServerOptions
            {
                Formats = formats,
                InitialFormat = initial?.Id ?? ServerFormat.NoFormatId,
                AllowCheats = _cheats.ButtonPressed,
                ShowDecks = _showDecks.ButtonPressed,
                Port = port,
                Name = $"{PlayerName} (хост)",
                Log = line => GD.Print($"[server] {line}"),
            });
            server.Start();
        }
        catch (SocketException e)
        {
            _error.Text = $"Не удалось открыть порт {port}: {e.Message}";
            return;
        }
        catch (Exception e)
        {
            _error.Text = $"Не удалось создать игру: {e.Message}";
            return;
        }

        await Connect("127.0.0.1", server.Port, server);
    }

    private async void OnJoin()
    {
        _error.Text = "";
        SaveSettings();
        if (!TryParseAddress(_address.Text, out var host, out var port))
        {
            _error.Text = $"Адрес в виде «адрес:порт», например 192.168.1.5:{MatchServer.DefaultPort}.";
            return;
        }

        await Connect(host, port, null);
    }

    private async Task Connect(string host, int port, MatchServer? hosted)
    {
        _connecting = true;
        UpdateControls();
        try
        {
            var client = await MatchClient.ConnectAsync(host, port, PlayerName);
            NetworkMatch.Current = new NetworkMatch(client, hosted);
            _deckSentForSeat = null;
            _notices.Clear();
        }
        catch (Exception e)
        {
            hosted?.Dispose();
            _error.Text = $"Не удалось подключиться к {host}:{port}: {e.Message}";
            if (DevDriver.Get("net") == "join" && ++_joinAttempts < 20)
                GetTree().CreateTimer(0.5).Timeout += OnJoin;
        }
        finally
        {
            _connecting = false;
            UpdateControls();
        }
    }

    private void OnReady()
    {
        if (Net is { } net && MySeat is { } seat)
            net.Client.SetReady(!seat.Ready);
    }

    private void Disconnect()
    {
        Net?.Dispose();
        NetworkMatch.Current = null;
        UpdateControls();
    }

    /// <summary>The format chosen for hosting (null: no deck checks).</summary>
    private GameFormat? HostFormat =>
        _format is not null && _format.Selected >= 0 && _format.Selected < GameFormat.BuiltIn.Count ? GameFormat.BuiltIn[_format.Selected] : null;

    /// <summary>The build of the lobby's format, as the server says.</summary>
    private static string? LobbyBuild(LobbyState lobby) =>
        lobby.Formats?.FirstOrDefault(f => f.Id == lobby.FormatId)?.Build;

    private static GameFormat? KnownFormat(string? formatId) =>
        GameFormat.BuiltIn.Concat(GameFormat.InDevelopment).FirstOrDefault(f => f.Id == formatId);

    /// <summary>
    /// The local cards of a format the server named (for checking deck codes and showing cards), or null.
    /// A format this client doesn't know is shown with the data of its build and today's behaviour.
    /// </summary>
    private static CardDatabase? LoadCards(string? formatId, string? build)
    {
        var format = KnownFormat(formatId);
        if (format?.Build is { } localBuild && build is not null && localBuild != build)
        {
            GD.Print($"Local card data not loaded: server format '{formatId}' uses build {build}, local format uses {localBuild}.");
            return null;
        }

        var serverBuild = formatId == ServerFormat.NoFormatId ? null : build;
        if (DevDriver.Get("data") is { } devData)
        {
            try
            {
                return CardDataStore.Load(devData, format, serverBuild).Cards;
            }
            catch (Exception e)
            {
                GD.Print($"Local card data not loaded: {e.Message}");
            }
        }

        if (format is null && serverBuild is not null)
        {
            if (!CardDataStore.Has(serverBuild))
                return null;
            try
            {
                return CardDataStore.Load(CardDataStore.PathFor(serverBuild), null, serverBuild).Cards;
            }
            catch (Exception e)
            {
                GD.Print($"Local card data not loaded: {e.Message}");
                return null;
            }
        }

        var cards = CardDataStore.TryLoad(format, out var error);
        if (cards is null)
            GD.Print($"Local card data not loaded: {error}");
        return cards;
    }

    /// <summary>The local cards of the lobby's format, or of the format chosen for hosting before connecting.</summary>
    private CardDatabase? LoadCards() =>
        Net?.Client.Lobby is { } lobby
            ? LoadCards(lobby.FormatId, LobbyBuild(lobby))
            : LoadCards(HostFormat?.Id ?? ServerFormat.NoFormatId, CardDataStore.BuildOf(HostFormat));

    /// <summary>Fills the lobby's format list from the server and shows its choice.</summary>
    private void UpdateLobbyFormats()
    {
        var lobby = Net?.Client.Lobby;
        var formats = lobby?.Formats ?? Array.Empty<FormatInfo>();
        var key = string.Join("|", formats.Select(f => f.Id)) + "#" + lobby?.FormatId;
        if (key != _shownFormats)
        {
            var formatChanged = _shownFormats?.Split('#').Last() != lobby?.FormatId;
            _shownFormats = key;
            _lobbyFormat.Clear();
            foreach (var format in formats)
                _lobbyFormat.AddItem(format.Name);
            var index = formats.ToList().FindIndex(f => f.Id == lobby?.FormatId);
            if (index >= 0)
                _lobbyFormat.Select(index);

            // Another format: deck codes and card names come from other card data.
            if (formatChanged)
            {
                _cardsForNames = null;
                _deck.ReloadSavedDecks();
                _deck.Revalidate();
            }
        }

        _lobbyFormat.Disabled = lobby is null || lobby.InMatch || formats.Count < 2;
        var build = lobby is null ? null : LobbyBuild(lobby);
        _downloadData.Visible = build is not null && !CardDataStore.Has(build);
        _downloadData.Disabled = _downloading;
    }

    private void OnLobbyFormatSelected(long index)
    {
        if (Net?.Client is { Lobby.Formats: { } formats } client && index >= 0 && index < formats.Count)
            client.ChooseFormat(formats[(int)index].Id);
    }

    private async void OnDownloadLobbyData()
    {
        if (Net?.Client.Lobby is not { } lobby || LobbyBuild(lobby) is not { } build)
            return;

        _downloading = true;
        _error.Text = $"Скачиваю данные карт билда {build} с HearthstoneJSON…";
        try
        {
            var (result, _) = await CardDataStore.DownloadAsync(build);
            _error.Text = $"Готово: {result.Converted} карт билда {build}.";
            _cardsForNames = null;
            _deck.ReloadSavedDecks();
            _deck.Revalidate();
        }
        catch (Exception e)
        {
            _error.Text = $"Не удалось скачать данные карт: {e.Message}";
        }
        finally
        {
            _downloading = false;
        }
    }

    private void StartMatch(NetworkMatch net)
    {
        var match = net.Client.Match!;
        var cards = LoadCards(match.FormatId, match.Build);

        MatchConfig.Current = new MatchConfig
        {
            Cards = cards,
            Network = net,
            AllowCheats = net.Client.Match!.Cheats,
        };
        SetProcess(false);
        GetTree().ChangeSceneToFile("res://scenes/match.tscn");
    }

    private string PlayerName => _name.Text.Trim().Length > 0 ? _name.Text.Trim() : "Игрок";

    private static bool TryParseAddress(string text, out string host, out int port)
    {
        text = text.Trim();
        host = text;
        port = MatchServer.DefaultPort;
        if (text.Length == 0)
            return false;

        // "host:port"; an IPv6 address goes in brackets: [::1]:7777.
        var colon = text.LastIndexOf(':');
        if (colon > 0 && text.IndexOf(':') == colon || text.StartsWith('[') && colon > text.IndexOf(']'))
        {
            if (!int.TryParse(text[(colon + 1)..], out port) || port is < 1 or > 65535)
                return false;
            host = text[..colon].Trim('[', ']');
        }

        return host.Length > 0;
    }

    /// <summary>IPv4 addresses of this computer, with the network they belong to (LAN, VPN).</summary>
    private static string LocalAddresses()
    {
        try
        {
            var addresses = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses
                    .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(a => $"{a.Address} ({n.Name})"))
                .ToList();
            var list = addresses.Count > 0 ? string.Join(", ", addresses) : "не найдены";
            return $"Адреса этого компьютера: {list}. Другу нужен один из них и порт. Через интернет: проброс порта на роутере, "
                   + "общая VPN-сеть (Radmin VPN, ZeroTier, Tailscale) или выделенный сервер (server/BrewStone.Server).";
        }
        catch (Exception)
        {
            return "";
        }
    }

    /// <summary>"1 Маназмей ×2, 2 Лакей Медива, ..." by cost, with names from the local card data.</summary>
    private string DeckContents(IReadOnlyList<string> ids)
    {
        var cards = _cardsForNames ??= LoadCards();
        return string.Join(", ", ids
            .GroupBy(id => id)
            .Select(g => (Card: cards is not null && cards.TryGet(g.Key, out var card) ? card : null, Id: g.Key, Count: g.Count()))
            .OrderBy(c => c.Card?.Cost ?? 0)
            .ThenBy(c => c.Card?.Name ?? c.Id, StringComparer.CurrentCulture)
            .Select(c => $"({c.Card?.Cost.ToString() ?? "?"}) {c.Card?.Name ?? c.Id}{(c.Count > 1 ? $" ×{c.Count}" : "")}"));
    }

    private CardDatabase? _cardsForNames;

    private void LoadSettings()
    {
        var config = Settings.Load();
        _name.Text = config.GetValue("network", "name", config.GetValue("player1", "name", "Игрок").AsString()).AsString();
        _address.Text = config.GetValue("network", "address", "").AsString();
        _port.Text = config.GetValue("network", "port", MatchServer.DefaultPort).AsInt32().ToString();
        _format.Select(Math.Clamp(config.GetValue("network", "format", 0).AsInt32(), 0, _format.ItemCount - 1));
        _cheats.ButtonPressed = config.GetValue("network", "cheats", false).AsBool();
        _showDecks.ButtonPressed = config.GetValue("network", "show_decks", false).AsBool();
        _deck.Value = new DeckSource(
            config.GetValue("network", "deck", config.GetValue("player1", "deck", "mage").AsString()).AsString(),
            config.GetValue("network", "code", config.GetValue("player1", "code", "").AsString()).AsString());
    }

    private void SaveSettings() => Settings.Update(config =>
    {
        config.SetValue("network", "name", _name.Text.Trim());
        config.SetValue("network", "address", _address.Text.Trim());
        config.SetValue("network", "port", int.TryParse(_port.Text, out var port) ? port : MatchServer.DefaultPort);
        config.SetValue("network", "format", _format.Selected);
        config.SetValue("network", "cheats", _cheats.ButtonPressed);
        config.SetValue("network", "show_decks", _showDecks.ButtonPressed);
        config.SetValue("network", "deck", _deck.Value.Key);
        config.SetValue("network", "code", _deck.Value.Code);
    });

    /// <summary>Automation for smoke tests: --net host|join, --address, --name, --deck, --cheats, --open-decks, --auto-ready.</summary>
    private void ApplyCommandLine()
    {
        if (DevDriver.Get("name") is { } name)
            _name.Text = name;
        if (DevDriver.Get("deck") is { } deck)
            _deck.SetFromText(deck);
        if (DevDriver.Get("address") is { } address)
            _address.Text = address;
        if (DevDriver.Get("port") is { } port)
            _port.Text = port;
        if (DevDriver.Get("format") is { } formatId)
            _format.Select(MainMenu.FormatIndex(formatId));
        if (DevDriver.Has("cheats"))
            _cheats.ButtonPressed = true;
        if (DevDriver.Has("open-decks"))
            _showDecks.ButtonPressed = true;
        _autoReady = DevDriver.Has("auto-ready");

        DevDriver.Install(this);
        switch (DevDriver.Get("net"))
        {
            case "host":
                Callable.From(OnHost).CallDeferred();
                break;
            case "join":
                Callable.From(OnJoin).CallDeferred();
                break;
        }
    }
}
