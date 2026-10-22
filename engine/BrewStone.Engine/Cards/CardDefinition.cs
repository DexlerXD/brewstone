using BrewStone.Engine.Cards.Effects;

namespace BrewStone.Engine.Cards;

/// <summary>
/// Immutable description of a card: what's printed on it.
/// Runtime state (damage, position, etc.) lives in entities, not here.
/// Cards are normally loaded from JSON, see <see cref="CardDatabase"/>.
/// </summary>
public sealed class CardDefinition
{
    /// <summary>Card id. We use HearthstoneJSON ids (e.g. CS2_029) where possible.</summary>
    public required string Id { get; init; }

    public required string Name { get; init; }

    public int Cost { get; init; }

    public required CardType Type { get; init; }

    public CardClass Class { get; init; } = CardClass.Neutral;

    /// <summary>Set the card was loaded from, e.g. "BASIC".</summary>
    public string Set { get; init; } = "";

    public int Attack { get; init; }

    /// <summary>Minion health, or hero health for hero cards.</summary>
    public int Health { get; init; }

    public int Durability { get; init; }

    public Keyword Keywords { get; init; }

    public int SpellDamage { get; init; }

    public string Text { get; init; } = "";

    public bool Collectible { get; init; } = true;

    /// <summary>What <see cref="OnPlay"/> targets. None means it has no target.</summary>
    public TargetType Target { get; init; } = TargetType.None;

    /// <summary>Spell effects, minion/weapon battlecry or hero power effect.</summary>
    public IReadOnlyList<EffectSpec> OnPlay { get; init; } = Array.Empty<EffectSpec>();

    public IReadOnlyList<EffectSpec> Deathrattle { get; init; } = Array.Empty<EffectSpec>();

    public IReadOnlyList<TriggerSpec> Triggers { get; init; } = Array.Empty<TriggerSpec>();

    public IReadOnlyList<AuraSpec> Auras { get; init; } = Array.Empty<AuraSpec>();

    /// <summary>For hero cards: id of the hero power.</summary>
    public string? HeroPowerId { get; init; }

    /// <summary>For hero cards: the hero power, resolved when the database is built.</summary>
    public CardDefinition? HeroPower { get; internal set; }

    public bool HasKeyword(Keyword keyword) => (Keywords & keyword) == keyword;

    public override string ToString() => $"{Name} ({Cost})";
}

/// <summary>"Whenever X happens, do Y" printed on a card.</summary>
public sealed class TriggerSpec
{
    public required TriggerEvent Event { get; init; }

    public TriggerScope Scope { get; init; } = TriggerScope.Friendly;

    public required IReadOnlyList<EffectSpec> Effects { get; init; }
}

/// <summary>Ongoing stat bonus a minion gives while it's in play (Raid Leader).</summary>
public sealed class AuraSpec
{
    public int Attack { get; init; }

    public int Health { get; init; }

    public required Selector To { get; init; }
}
