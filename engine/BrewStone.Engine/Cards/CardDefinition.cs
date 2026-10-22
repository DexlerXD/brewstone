using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Cards;

/// <summary>
/// Everything an effect needs to know when it resolves.
/// </summary>
/// <param name="Game">The game the effect happens in.</param>
/// <param name="Controller">The player who played the card / used the power.</param>
/// <param name="Source">The card, minion or hero power source entity.</param>
/// <param name="Target">The chosen target, if the card has one.</param>
public sealed record EffectContext(Game Game, Player Controller, Entity Source, Character? Target)
{
    /// <summary>Target, asserting that the card actually requires one.</summary>
    public Character RequiredTarget =>
        Target ?? throw new InvalidOperationException("This effect requires a target.");
}

/// <summary>
/// A spell effect, battlecry or hero power.
/// For now effects are plain C# code; a declarative data format
/// for user-made cards will be built on top of this later.
/// </summary>
public delegate void Effect(EffectContext context);

/// <summary>
/// Immutable description of a card: what's printed on it.
/// Runtime state (damage, position, etc.) lives in entities, not here.
/// </summary>
public sealed record CardDefinition
{
    /// <summary>Card id. We use HearthstoneJSON ids (e.g. CS2_029) where possible.</summary>
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required int Cost { get; init; }

    public required CardType Type { get; init; }

    public CardClass Class { get; init; } = CardClass.Neutral;

    public int Attack { get; init; }

    public int Health { get; init; }

    public Keyword Keywords { get; init; }

    public string Text { get; init; } = "";

    public bool Collectible { get; init; } = true;

    /// <summary>What <see cref="OnPlay"/> targets. None means it has no target.</summary>
    public TargetType Target { get; init; } = TargetType.None;

    /// <summary>
    /// Spell effect, minion battlecry or hero power effect.
    /// </summary>
    public Effect? OnPlay { get; init; }

    public bool HasKeyword(Keyword keyword) => (Keywords & keyword) == keyword;

    public override string ToString() => $"{Name} ({Cost})";
}
