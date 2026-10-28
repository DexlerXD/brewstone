using BrewStone.Engine.Cards;

namespace BrewStone.Engine;

public sealed record PlayerSetup
{
    public required string Name { get; init; }

    /// <summary>A card of type Hero; it brings its health and hero power.</summary>
    public required CardDefinition Hero { get; init; }

    public required IReadOnlyList<CardDefinition> Deck { get; init; }
}

public sealed record GameSetup
{
    public const string DefaultCoinId = "GAME_005";

    /// <summary>This player goes first.</summary>
    public required PlayerSetup First { get; init; }

    public required PlayerSetup Second { get; init; }

    public ulong Seed { get; init; }

    /// <summary>
    /// Turn off to keep decks in the given order (top = index 0).
    /// Useful for tests and puzzles.
    /// </summary>
    public bool ShuffleDecks { get; init; } = true;

    /// <summary>Cards available to effects (tokens, The Coin, totems...).</summary>
    public CardDatabase Cards { get; init; } = CardDatabase.Default;

    /// <summary>Card the second player gets at the start (The Coin).</summary>
    public string CoinId { get; init; } = DefaultCoinId;

    /// <summary>Who answers the mulligan, Discover and other choices. By default: keep, pick at random.</summary>
    public IPlayerChoices Choices { get; init; } = RandomChoices.Instance;

    /// <summary>
    /// The dominant player (0 or 1): when both players' triggers answer the same event, all of this
    /// player's resolve first (Hearthstone's "Dominant Player", PLAYER_ID 1). It doesn't depend on who
    /// goes first. Null: picked from <see cref="Seed"/>, so the same seed always gives the same one.
    /// </summary>
    public int? DominantPlayer { get; init; }

    /// <summary>
    /// If set, random cards ("add a random Dragon to your hand") only come from this format,
    /// and the game is played by the rules of its patch.
    /// </summary>
    public Decks.GameFormat? Format { get; init; }

    /// <summary>
    /// The rules to play by, if not the format's (tests of rules that changed between patches).
    /// Null: the format's rules, or <see cref="RuleSet.Default"/> without a format.
    /// </summary>
    public RuleSet? Rules { get; init; }
}

/// <summary>Result of a player action. Failed actions never change game state.</summary>
public readonly record struct ActionResult(bool Success, string? Error)
{
    public static ActionResult Ok() => new(true, null);

    public static ActionResult Fail(string error) => new(false, error);

    public override string ToString() => Success ? "OK" : $"Failed: {Error}";
}
