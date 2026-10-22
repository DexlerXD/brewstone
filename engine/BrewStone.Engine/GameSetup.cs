using BrewStone.Engine.Cards;

namespace BrewStone.Engine;

public sealed record PlayerSetup
{
    public required string Name { get; init; }

    public required string HeroName { get; init; }

    public required CardDefinition HeroPower { get; init; }

    public required IReadOnlyList<CardDefinition> Deck { get; init; }

    public int HeroHealth { get; init; } = 30;
}

public sealed record GameSetup
{
    /// <summary>This player goes first.</summary>
    public required PlayerSetup First { get; init; }

    public required PlayerSetup Second { get; init; }

    public ulong Seed { get; init; }

    /// <summary>
    /// Turn off to keep decks in the given order (top = index 0).
    /// Useful for tests and puzzles.
    /// </summary>
    public bool ShuffleDecks { get; init; } = true;
}

/// <summary>Result of a player action. Failed actions never change game state.</summary>
public readonly record struct ActionResult(bool Success, string? Error)
{
    public static ActionResult Ok() => new(true, null);

    public static ActionResult Fail(string error) => new(false, error);

    public override string ToString() => Success ? "OK" : $"Failed: {Error}";
}
