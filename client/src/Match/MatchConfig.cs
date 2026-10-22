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

    public required CardDatabase Cards { get; init; }

    public required PlayerSetup First { get; init; }

    public required PlayerSetup Second { get; init; }

    public GameFormat? Format { get; init; }

    public ulong Seed { get; init; }

    /// <summary>The second player is a bot; otherwise both play on this computer.</summary>
    public bool VersusBot { get; init; }

    /// <summary>Both players are bots (watching bot games, smoke tests).</summary>
    public bool BothBots { get; init; }

    /// <summary>The table is always shown through player 1's eyes.</summary>
    public bool HasBot => VersusBot || BothBots;

    public bool AllowCheats { get; init; }

    /// <summary>Show both hands and all secrets.</summary>
    public bool RevealAll { get; init; }

    /// <summary>Hotseat: hide the table between turns until the next player clicks.</summary>
    public bool HandoffScreen { get; init; }

    public GameSession CreateSession() => new(
        new GameSetup
        {
            First = First,
            Second = Second,
            Seed = Seed,
            Cards = Cards,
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

    public bool IsHuman(int player) => !BothBots && (!VersusBot || player == 0);
}
