using System.Net;
using System.Net.Sockets;
using System.Reflection;
using BrewStone.Engine;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Events;
using BrewStone.Engine.Hosting;

namespace BrewStone.Net;

public sealed record MatchServerOptions
{
    /// <summary>Card data the games run with (behaviour plus an imported snapshot).</summary>
    public required CardDatabase Cards { get; init; }

    /// <summary>Decks must be legal in this format; null allows any implemented card.</summary>
    public GameFormat? Format { get; init; }

    /// <summary>Accept debug commands (add cards, fill mana) from both players.</summary>
    public bool AllowCheats { get; init; }

    /// <summary>Players see each other's decks (class and cards) in the lobby. Off: only that a deck is chosen.</summary>
    public bool ShowDecks { get; init; }

    /// <summary>TCP port; 0 picks a free one (see <see cref="MatchServer.Port"/>).</summary>
    public int Port { get; init; } = MatchServer.DefaultPort;

    public string Name { get; init; } = "BrewStone";

    /// <summary>Where to write what happens (connections, games). Called from any thread.</summary>
    public Action<string>? Log { get; init; }
}

/// <summary>
/// A server for one match between two players: a lobby with two seats, then games
/// (with rematches) run by a <see cref="GameSession"/>. Players who drop out can come back
/// to their seat with their token; the game waits for them.
///
/// The server is the only one that knows the whole game: each player gets their own view
/// and events with the opponent's hidden cards removed (<see cref="Visibility"/>), and
/// commands are always applied as the player of the seat they came from.
/// </summary>
public sealed class MatchServer : IDisposable
{
    public const int DefaultPort = 7777;

    private static readonly Dictionary<Type, PropertyInfo[]> CardIdProperties = new();

    private readonly MatchServerOptions _options;
    private readonly object _gate = new();
    private readonly Seat[] _seats = { new(), new() };
    private readonly List<NetConnection> _newcomers = new();
    private readonly CancellationTokenSource _stop = new();
    private TcpListener? _listener;
    private GameSession? _session;
    private int _matchNumber;
    private volatile bool _gameOver;

    /// <summary>For the game thread: who gets updates, as (connection, player index) per seat.</summary>
    private (NetConnection? Connection, int Player)[] _audience = Array.Empty<(NetConnection?, int)>();

    private sealed class Seat
    {
        public NetConnection? Connection;
        public string? Name;
        public string? Token;
        public bool Ready;
        public bool WantsRematch;
        public DeckSource? Deck;
        public PlayerSetup? Setup;
        public IReadOnlyList<string> DeckProblems = Array.Empty<string>();

        /// <summary>Player index in the current game.</summary>
        public int Player;
    }

    public MatchServer(MatchServerOptions options)
    {
        _options = options;
    }

    /// <summary>The port the server listens on (after <see cref="Start"/>).</summary>
    public int Port { get; private set; }

    public void Start()
    {
        _listener = CreateListener(_options.Port);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        Log($"Listening on port {Port}.");
        _ = Task.Run(AcceptLoop);
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener?.Stop();
        lock (_gate)
        {
            foreach (var connection in _seats.Select(s => s.Connection).Concat(_newcomers).OfType<NetConnection>().ToList())
                connection.Close("Сервер остановлен.");
            _session?.Dispose();
            _session = null;
        }
    }

    private static TcpListener CreateListener(int port)
    {
        try
        {
            var listener = new TcpListener(IPAddress.IPv6Any, port);
            listener.Server.DualMode = true;
            return listener;
        }
        catch (SocketException)
        {
            return new TcpListener(IPAddress.Any, port);
        }
    }

    private async Task AcceptLoop()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener!.AcceptTcpClientAsync(_stop.Token);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }

            var connection = new NetConnection(client) { Received = OnReceived };
            connection.Closed += OnClosed;
            lock (_gate)
                _newcomers.Add(connection);
            Log($"Connection from {connection.RemoteAddress}.");
            connection.Start();
        }
    }

    private void OnReceived(NetConnection connection, NetMessage message)
    {
        lock (_gate)
        {
            try
            {
                Handle(connection, message);
            }
            catch (Exception e)
            {
                Log($"Error handling {message.GetType().Name}: {e}");
                connection.Send(new Notice($"Ошибка сервера: {e.Message}"));
            }
        }
    }

    private void Handle(NetConnection connection, NetMessage message)
    {
        var index = Array.FindIndex(_seats, s => s.Connection == connection);
        if (index < 0)
        {
            if (message is Hello hello)
                Join(connection, hello);
            else
                connection.Close("Сначала нужно представиться.");
            return;
        }

        var seat = _seats[index];
        switch (message)
        {
            case ChooseDeck choose:
                ChooseDeckFor(seat, choose.Deck);
                BroadcastLobby();
                break;

            case SetReady ready:
                if (ready.Ready && seat.Setup is null)
                {
                    connection.Send(new Notice("Сначала выберите колоду, которую можно использовать."));
                    break;
                }

                seat.Ready = ready.Ready;
                BroadcastLobby();
                TryStartMatch();
                break;

            case SendCommand send when _session is not null:
                _session.Send(send.Command with { Player = seat.Player });
                break;

            case SendCommand:
                connection.Send(new Notice("Партия ещё не началась."));
                break;

            case Aim aim when _session is not null:
                foreach (var other in _seats.Where(s => s != seat))
                    other.Connection?.Send(new OpponentAim(aim.Info, aim.HeldCard));
                break;

            case Aim:
                break;

            case AskRematch when _session is not null:
                seat.WantsRematch = true;
                if (_seats.All(s => s.WantsRematch))
                {
                    StartMatch();
                }
                else
                {
                    connection.Send(new Notice("Ждём, согласится ли соперник на ещё одну партию."));
                    Other(index).Connection?.Send(new Notice($"{seat.Name} предлагает сыграть ещё раз."));
                }

                break;

            case AskRematch:
                connection.Send(new Notice("Соперника нет на сервере: дождитесь, пока кто-то зайдёт."));
                break;
        }
    }

    private Seat Other(int index) => _seats[1 - index];

    private void Join(NetConnection connection, Hello hello)
    {
        if (hello.Protocol != NetMessage.ProtocolVersion)
        {
            Refuse(connection, $"Разные версии игры (протокол {hello.Protocol}, у сервера {NetMessage.ProtocolVersion}). Обновите BrewStone.");
            return;
        }

        // Back to an old seat: by token, or by name (after restarting the game the token is gone).
        var index = hello.Token is { } token
            ? Array.FindIndex(_seats, s => s.Token == token && s.Connection is null)
            : -1;
        if (index < 0 && _session is not null)
            index = Array.FindIndex(_seats, s => s.Connection is null && s.Name == hello.Name.Trim());
        var returning = index >= 0;
        if (!returning)
            index = Array.FindIndex(_seats, s => s.Connection is null && s.Name is null);

        if (index < 0)
        {
            Refuse(connection, "На сервере уже два игрока.");
            return;
        }

        var seat = _seats[index];
        _newcomers.Remove(connection);
        seat.Connection = connection;
        if (!returning)
        {
            var name = string.IsNullOrWhiteSpace(hello.Name) ? $"Игрок {index + 1}" : hello.Name.Trim();
            if (Other(index).Name == name)
                name += " (2)";
            seat.Name = name;
            seat.Token = Guid.NewGuid().ToString("N");
            seat.Ready = false;
            seat.WantsRematch = false;
        }

        Log($"{seat.Name} {(returning ? "is back in" : "takes")} seat {index + 1} ({connection.RemoteAddress}).");
        connection.Send(new Welcome(index, seat.Name!, seat.Token!, _options.Name));
        UpdateAudience();
        BroadcastLobby();

        if (returning && _session is not null)
        {
            connection.Send(new MatchStarted(_matchNumber, seat.Player, PlayerNames(), _options.AllowCheats));
            _session.Send(new RefreshCommand { Player = seat.Player });
            Other(index).Connection?.Send(new Notice($"{seat.Name} снова в игре."));
        }
    }

    private void Refuse(NetConnection connection, string reason)
    {
        Log($"Refused {connection.RemoteAddress}: {reason}");
        connection.Send(new Refused(reason));
        connection.Close(reason);
    }

    private void OnClosed(NetConnection connection)
    {
        lock (_gate)
        {
            _newcomers.Remove(connection);
            var index = Array.FindIndex(_seats, s => s.Connection == connection);
            if (index < 0)
                return;

            var seat = _seats[index];
            seat.Connection = null;
            seat.Ready = false;
            Log($"{seat.Name} left ({connection.CloseReason ?? "closed"}).");

            if (_session is null || _gameOver)
            {
                // Between games the seat is simply free again, and the next game starts from the lobby.
                _session?.Dispose();
                _session = null;
                _seats[index] = new Seat();
            }
            else
            {
                Other(index).Connection?.Send(new Notice($"{seat.Name} отключился. Партия ждёт, пока он вернётся."));
                Other(index).Connection?.Send(new OpponentAim(null)); // their arrow goes away
            }

            UpdateAudience();
            BroadcastLobby();
        }
    }

    private void ChooseDeckFor(Seat seat, DeckSource deck)
    {
        seat.Deck = deck;
        seat.Ready = false;
        var (setup, problems) = deck.TryBuild(_options.Cards, seat.Name ?? "", _options.Format, Random.Shared.Next());
        seat.Setup = setup;
        seat.DeckProblems = problems;
    }

    private void TryStartMatch()
    {
        if (_session is null && _seats.All(s => s.Connection is not null && s.Ready && s.Setup is not null))
            StartMatch();
    }

    private void StartMatch()
    {
        _session?.Dispose();

        var first = Random.Shared.Next(2);
        _seats[first].Player = 0;
        _seats[1 - first].Player = 1;
        PlayerSetup SetupOf(int seat) => _seats[seat].Setup! with { Name = _seats[seat].Name! };

        var session = new GameSession(
            new GameSetup
            {
                First = SetupOf(first),
                Second = SetupOf(1 - first),
                Seed = (ulong)Random.Shared.NextInt64(),
                Cards = _options.Cards,
                Format = _options.Format,
            },
            new SessionOptions { AllowCheats = _options.AllowCheats });
        session.UpdateQueued += () => Pump(session);
        _session = session;
        _gameOver = false;
        _matchNumber++;

        foreach (var seat in _seats)
        {
            seat.Ready = false;
            seat.WantsRematch = false;
            seat.Connection?.Send(new MatchStarted(_matchNumber, seat.Player, PlayerNames(), _options.AllowCheats));
        }

        Log($"Game {_matchNumber}: {_seats[first].Name} vs {_seats[1 - first].Name}.");
        UpdateAudience();
        BroadcastLobby();
        session.Start();
    }

    private IReadOnlyList<string> PlayerNames() =>
        _seats.OrderBy(s => s.Player).Select(s => s.Name ?? "?").ToList();

    private void UpdateAudience() =>
        Volatile.Write(ref _audience, _seats.Select(s => (s.Connection, s.Player)).ToArray());

    /// <summary>On the game thread: sends each player their cut of every new update.</summary>
    private void Pump(GameSession session)
    {
        if (!ReferenceEquals(session, _session))
            return;

        while (session.TryGetUpdate(out var update))
        {
            if (update is SessionCrashed crash)
                Log($"The engine crashed: {crash.Error}");
            if (update.Views[0].Phase == GamePhase.Over && !_gameOver)
            {
                _gameOver = true;
                Log(update.Views[0].Winner is { } winner ? $"Game over: {update.Views[0].Players[winner].Name} wins." : "Game over: a draw.");
            }

            foreach (var (connection, player) in Volatile.Read(ref _audience))
            {
                if (connection is null || Visibility.ForPlayer(update, player) is not { } own)
                    continue;
                connection.Send(new MatchUpdate(own, CardNames(own)));
            }
        }
    }

    /// <summary>Names of the cards the events mention by card id.</summary>
    private IReadOnlyDictionary<string, string> CardNames(SessionUpdate update)
    {
        var names = new Dictionary<string, string>();
        if (update is not EventsUpdate events)
            return names;

        void Add(string? id)
        {
            if (!string.IsNullOrEmpty(id) && !names.ContainsKey(id) && _options.Cards.TryGet(id, out var card))
                names[id] = card.Name;
        }

        foreach (var e in events.Events)
        {
            if (e is ChoiceMade choice)
            {
                foreach (var option in choice.Options)
                    Add(option);
            }

            PropertyInfo[] properties;
            lock (CardIdProperties)
            {
                if (!CardIdProperties.TryGetValue(e.GetType(), out properties!))
                {
                    properties = e.GetType().GetProperties()
                        .Where(p => p.PropertyType == typeof(string) && p.Name is "CardDefinitionId" or "HeroPowerId")
                        .ToArray();
                    CardIdProperties[e.GetType()] = properties;
                }
            }

            foreach (var property in properties)
                Add(property.GetValue(e) as string);
        }

        return names;
    }

    private void BroadcastLobby()
    {
        for (var i = 0; i < _seats.Length; i++)
            _seats[i].Connection?.Send(LobbyFor(i));
    }

    /// <summary>The lobby as one seat may see it: the other player's deck only with "show decks".</summary>
    private LobbyState LobbyFor(int viewer)
    {
        SeatInfo Info(int index)
        {
            var s = _seats[index];
            var visible = index == viewer || _options.ShowDecks;
            return visible
                ? new SeatInfo(s.Name, s.Connection is not null, s.Ready, s.Deck, s.Setup?.Hero.Class, s.DeckProblems,
                    s.Deck is not null, s.Setup?.Deck.Select(c => c.Id).ToList())
                : new SeatInfo(s.Name, s.Connection is not null, s.Ready, null, null,
                    s.DeckProblems.Count > 0 ? new[] { "hidden" } : Array.Empty<string>(), s.Deck is not null);
        }

        return new LobbyState(
            Enumerable.Range(0, _seats.Length).Select(Info).ToList(),
            _options.Format?.Name ?? "Без проверки колод",
            _options.AllowCheats,
            _session is not null,
            _options.ShowDecks);
    }

    private void Log(string text) => _options.Log?.Invoke(text);
}
