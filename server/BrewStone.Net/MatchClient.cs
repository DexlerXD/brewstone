using System.Collections.Concurrent;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Hosting;

namespace BrewStone.Net;

/// <summary>
/// The player's side of a connection to a <see cref="MatchServer"/>. Call <see cref="Poll"/>
/// regularly (every frame) from one thread; it applies lobby and match messages to the
/// properties here and queues game updates and notices for <see cref="TryGetUpdate"/> and
/// <see cref="TryGetNotice"/>. Sending is safe from any thread and never blocks.
/// </summary>
public sealed class MatchClient : IDisposable
{
    private readonly string _host;
    private readonly int _port;
    private readonly Queue<SessionUpdate> _updates = new();
    private readonly Queue<string> _notices = new();
    private readonly ConcurrentDictionary<string, string> _cardNames = new();
    private NetConnection _connection;

    private MatchClient(NetConnection connection, string host, int port, string name)
    {
        _connection = connection;
        _host = host;
        _port = port;
        Name = name;
    }

    /// <summary>Connects and introduces itself. Throws (SocketException, IOException...) if the server can't be reached.</summary>
    public static async Task<MatchClient> ConnectAsync(string host, int port, string name, CancellationToken cancellation = default)
    {
        var connection = await NetConnection.ConnectAsync(host, port, cancellation);
        var client = new MatchClient(connection, host, port, name);
        connection.Start();
        connection.Send(new Hello(name, NetMessage.ProtocolVersion));
        return client;
    }

    public string Address => $"{_host}:{_port}";

    /// <summary>The name the server gave us (it may add " (2)" to make it unique).</summary>
    public string Name { get; private set; }

    /// <summary>Lobby seat, once welcomed.</summary>
    public int? Seat { get; private set; }

    public string? Token { get; private set; }

    public string? ServerName { get; private set; }

    public LobbyState? Lobby { get; private set; }

    /// <summary>The game in progress (or just finished), if any.</summary>
    public MatchStarted? Match { get; private set; }

    public bool IsConnected => _connection.IsOpen;

    /// <summary>Why we're not connected: the server refused us or the connection broke.</summary>
    public string? DisconnectReason { get; private set; }

    /// <summary>Raised from <see cref="Poll"/> when a new game starts (also a rematch, or our game after reconnecting).</summary>
    public event Action<MatchStarted>? MatchStartedReceived;

    public void Poll()
    {
        while (_connection.TryReceive(out var message))
        {
            switch (message)
            {
                case Welcome welcome:
                    Seat = welcome.Seat;
                    Name = welcome.Name;
                    Token = welcome.Token;
                    ServerName = welcome.ServerName;
                    break;
                case LobbyState lobby:
                    Lobby = lobby;
                    break;
                case MatchStarted started:
                    var isNewGame = Match?.Match != started.Match;
                    Match = started;
                    OpponentAim = null;
                    OpponentHeldCard = null;
                    if (isNewGame)
                        _updates.Clear();
                    MatchStartedReceived?.Invoke(started);
                    break;
                case MatchUpdate update:
                    foreach (var (id, name) in update.CardNames)
                        _cardNames[id] = name;
                    _updates.Enqueue(update.Update);
                    break;
                case Notice notice:
                    _notices.Enqueue(notice.Text);
                    break;
                case OpponentAim aim:
                    OpponentAim = aim.Info;
                    OpponentHeldCard = aim.HeldCard;
                    break;
                case Refused refused:
                    DisconnectReason = refused.Reason;
                    break;
            }
        }

        if (!_connection.IsOpen)
            DisconnectReason ??= _connection.CloseReason ?? "Соединение закрыто.";
    }

    public bool TryGetUpdate(out SessionUpdate update) => _updates.TryDequeue(out update!);

    public bool TryGetNotice(out string notice) => _notices.TryDequeue(out notice!);

    /// <summary>A card's name as the server knows it (from the events seen so far).</summary>
    public string? CardName(string id) => _cardNames.TryGetValue(id, out var name) ? name : null;

    public void ChooseDeck(DeckSource deck) => _connection.Send(new ChooseDeck(deck));

    public void SetReady(bool ready) => _connection.Send(new SetReady(ready));

    /// <summary>Asks the server to play the next game in another of its formats (<see cref="LobbyState.Formats"/>).</summary>
    public void ChooseFormat(string formatId) => _connection.Send(new ChooseFormat(formatId));

    public void Send(Command command) => _connection.Send(new SendCommand(command));

    public void AskRematch() => _connection.Send(new AskRematch());

    /// <summary>Tells the other player where we're aiming (null: stopped).</summary>
    public void SendAim(AimInfo? aim, int? heldCard = null) => _connection.Send(new Aim(aim, heldCard));

    /// <summary>The card the other player holds in their hand right now, if any.</summary>
    public int? OpponentHeldCard { get; private set; }

    /// <summary>The other player's targeting arrow, if they're aiming.</summary>
    public AimInfo? OpponentAim { get; private set; }

    /// <summary>Connects again and asks for our old seat back (the game continues where it was).</summary>
    public async Task ReconnectAsync(CancellationToken cancellation = default)
    {
        var connection = await NetConnection.ConnectAsync(_host, _port, cancellation);
        _connection.Dispose();
        _connection = connection;
        DisconnectReason = null;
        connection.Start();
        connection.Send(new Hello(Name, NetMessage.ProtocolVersion, Token));
    }

    public void Dispose() => _connection.Close();
}
