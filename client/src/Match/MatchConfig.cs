using BrewStone.Engine;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Hosting;

namespace BrewStone.Client.Match;

/// <summary>Everything needed to start (or restart) a local match. Set by the menu, read by the match screen.</summary>
public sealed record MatchConfig
{
    /// <summary>The match the menu asked for; the match scene picks it up.</summary>
    public static MatchConfig? Current { get; set; }

    /// <summary>Card data on this computer. Optional in network games (the server has its own).</summary>
    public CardDatabase? Cards { get; init; }

    /// <summary>Local games: the decks. Null in network games.</summary>
    public PlayerSetup? First { get; init; }

    public PlayerSetup? Second { get; init; }

    /// <summary>Set for a game on a server.</summary>
    public NetworkMatch? Network { get; init; }

    public GameFormat? Format { get; init; }

    public ulong Seed { get; init; }

    /// <summary>The second player is a bot; otherwise both play on this computer.</summary>
    public bool VersusBot { get; init; }

    /// <summary>Both players are bots (watching bot games, smoke tests).</summary>
    public bool BothBots { get; init; }

    public bool HasBot => VersusBot || BothBots;

    /// <summary>The table is always shown through the same player's eyes (<see cref="LocalPlayer"/>).</summary>
    public bool FixedViewer => HasBot || Network is not null;

    /// <summary>The player sitting at this computer when <see cref="FixedViewer"/>.</summary>
    public int LocalPlayer => Network?.You ?? 0;

    public bool AllowCheats { get; init; }

    /// <summary>Show both hands and all secrets.</summary>
    public bool RevealAll { get; init; }

    /// <summary>Hotseat: hide the table between turns until the next player clicks.</summary>
    public bool HandoffScreen { get; init; }

    /// <summary>Starts the game: a new local session, or the network connection.</summary>
    public IMatchConnection Connect() => Network ?? (IMatchConnection)new LocalMatch(CreateSession());

    private GameSession CreateSession() => new(
        new GameSetup
        {
            First = First ?? throw new InvalidOperationException("A local game needs decks."),
            Second = Second ?? throw new InvalidOperationException("A local game needs decks."),
            Seed = Seed,
            Cards = Cards ?? throw new InvalidOperationException("A local game needs card data."),
            Format = Format,
        },
        new SessionOptions
        {
            AllowCheats = AllowCheats,
            RevealAll = RevealAll,
            Bots = BothBots
                ? new Dictionary<int, IBot> { [0] = new SimpleBot((int)(Seed % int.MaxValue)), [1] = new SimpleBot((int)(Seed % int.MaxValue) + 1) }
                : VersusBot
                    ? new Dictionary<int, IBot> { [1] = new SimpleBot((int)(Seed % int.MaxValue)) }
                    : new Dictionary<int, IBot>(),
        });

    /// <summary>Same decks and options, new shuffle.</summary>
    public MatchConfig Rematch() => this with { Seed = (ulong)Random.Shared.NextInt64() };

    public bool IsHuman(int player) =>
        Network is not null ? player == Network.You : !BothBots && (!VersusBot || player == 0);
}
