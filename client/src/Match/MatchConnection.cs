using BrewStone.Engine.Hosting;
using BrewStone.Net;

namespace BrewStone.Client.Match;

/// <summary>Where the match screen gets its game from: a session on this computer or a server.</summary>
public interface IMatchConnection : IDisposable
{
    bool TryGetUpdate(out SessionUpdate update);

    /// <summary>Sends a command; <see cref="Command.Player"/> is the acting player.</summary>
    void Send(Command command);

    /// <summary>Whether both hands can be shown (only in local games).</summary>
    bool CanReveal { get; }

    bool RevealAll { get; set; }

    /// <summary>A card's name, if the connection knows it (the server tells names along with events).</summary>
    string? CardName(string id);

    /// <summary>Tells the other player where we're aiming (network games only).</summary>
    void SendAim(AimInfo? aim, int? heldCard)
    {
    }

    /// <summary>The other player's targeting arrow (network games only).</summary>
    AimInfo? OpponentAim => null;

    /// <summary>The card the other player holds in hand (network games only).</summary>
    int? OpponentHeldCard => null;
}

/// <summary>A game run by a <see cref="GameSession"/> on this computer (hotseat, against a bot).</summary>
public sealed class LocalMatch : IMatchConnection
{
    private readonly GameSession _session;

    public LocalMatch(GameSession session)
    {
        _session = session;
        _session.Start();
    }

    public bool TryGetUpdate(out SessionUpdate update) => _session.TryGetUpdate(out update);

    public void Send(Command command) => _session.Send(command);

    public bool CanReveal => true;

    public bool RevealAll
    {
        get => _session.RevealAll;
        set => _session.RevealAll = value;
    }

    public string? CardName(string id) => _session.Game.Cards.TryGet(id, out var card) ? card.Name : null;

    public void Dispose() => _session.Dispose();
}

/// <summary>
/// A connection to a match server, kept while moving between the lobby and the match screen.
/// When this player hosts, the server runs in this process too and stops with the connection.
/// </summary>
public sealed class NetworkMatch : IMatchConnection
{
    public NetworkMatch(MatchClient client, MatchServer? hostedServer)
    {
        Client = client;
        HostedServer = hostedServer;
    }

    /// <summary>The network game in progress, shared by the lobby and the match screen.</summary>
    public static NetworkMatch? Current { get; set; }

    public MatchClient Client { get; }

    public MatchServer? HostedServer { get; }

    /// <summary>Counts games on the server; changes on a rematch.</summary>
    public int MatchNumber => Client.Match?.Match ?? 0;

    /// <summary>This player's index in the current game.</summary>
    public int You => Client.Match?.You ?? 0;

    public bool TryGetUpdate(out SessionUpdate update)
    {
        Client.Poll();
        return Client.TryGetUpdate(out update);
    }

    public void Send(Command command) => Client.Send(command);

    public void SendAim(AimInfo? aim, int? heldCard) => Client.SendAim(aim, heldCard);

    public AimInfo? OpponentAim => Client.OpponentAim;

    public int? OpponentHeldCard => Client.OpponentHeldCard;

    public bool CanReveal => false;

    public bool RevealAll
    {
        get => false;
        set { }
    }

    public string? CardName(string id) => Client.CardName(id);

    public void Dispose()
    {
        Client.Dispose();
        HostedServer?.Dispose();
        if (Current == this)
            Current = null;
    }
}
