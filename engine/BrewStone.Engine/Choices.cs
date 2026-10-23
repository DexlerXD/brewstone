using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;

namespace BrewStone.Engine;

public enum ChoiceKind
{
    /// <summary>Pick one of three cards to add to your hand (or draw from your deck).</summary>
    Discover,

    /// <summary>Pick one of three adaptations for a minion.</summary>
    Adapt,
}

/// <summary>A choice a player has to make in the middle of an effect.</summary>
/// <param name="Kind">What the choice is for.</param>
/// <param name="Options">The cards to pick from (usually three).</param>
/// <param name="Source">The card, minion or hero the effect comes from.</param>
public sealed record ChoiceRequest(ChoiceKind Kind, IReadOnlyList<CardDefinition> Options, Entity Source);

/// <summary>
/// Asks players for decisions the engine can't make itself: the mulligan and choices in the
/// middle of an effect (Discover, Adapt). The engine calls these synchronously, so whoever runs
/// the game (the server) waits for the player's answer here. Every answer is written to the log.
/// </summary>
public interface IPlayerChoices
{
    /// <summary>Which cards of the starting hand to replace (card ids). Empty keeps the hand.</summary>
    IReadOnlyCollection<int> Mulligan(Game game, Player player, IReadOnlyList<Card> startingHand);

    /// <summary>
    /// Both players' mulligans, asked at the same time (index = player). Answers come before
    /// any card is replaced. By default asks one player after the other.
    /// </summary>
    IReadOnlyList<IReadOnlyCollection<int>> MulliganAll(Game game, IReadOnlyList<Player> players) =>
        players.Select(p => Mulligan(game, p, p.Hand.ToList())).ToList();

    /// <summary>Index of the chosen option in <see cref="ChoiceRequest.Options"/>.</summary>
    int Choose(Game game, Player player, ChoiceRequest request);
}

/// <summary>Keeps every starting hand and picks options at random (with the game's RNG, so games stay repeatable).</summary>
public sealed class RandomChoices : IPlayerChoices
{
    public static readonly RandomChoices Instance = new();

    public IReadOnlyCollection<int> Mulligan(Game game, Player player, IReadOnlyList<Card> startingHand) =>
        Array.Empty<int>();

    public int Choose(Game game, Player player, ChoiceRequest request) => game.Rng.Next(request.Options.Count);
}

/// <summary>Answers from functions; handy for tests and simple bots.</summary>
public sealed class ScriptedChoices : IPlayerChoices
{
    public Func<Player, IReadOnlyList<Card>, IEnumerable<int>>? OnMulligan { get; init; }

    public Func<Player, ChoiceRequest, int>? OnChoose { get; init; }

    public IReadOnlyCollection<int> Mulligan(Game game, Player player, IReadOnlyList<Card> startingHand) =>
        OnMulligan?.Invoke(player, startingHand).ToList() ?? (IReadOnlyCollection<int>)Array.Empty<int>();

    public int Choose(Game game, Player player, ChoiceRequest request) =>
        OnChoose?.Invoke(player, request) ?? 0;
}
