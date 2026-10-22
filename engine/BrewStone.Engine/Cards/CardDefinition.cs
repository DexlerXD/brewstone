using System.Runtime.CompilerServices;
using BrewStone.Engine.Cards.Effects;

namespace BrewStone.Engine.Cards;

/// <summary>
/// Immutable description of a card: what's printed on it and what it does.
/// Runtime state (damage, position, etc.) lives in entities, not here.
///
/// A card has two layers: data (name, cost, stats, text — can come from a
/// HearthstoneJSON snapshot of a specific game build) and behaviour (effects,
/// triggers, auras — written by us). See <see cref="CardDatabase"/>.
/// </summary>
public sealed record CardDefinition
{
    /// <summary>Card id. We use HearthstoneJSON ids (e.g. CS2_029) where possible.</summary>
    public required string Id { get; init; }

    /// <summary>Hearthstone's numeric id, used by deck codes. Null for custom cards.</summary>
    public int? DbfId { get; init; }

    public required string Name { get; init; }

    public int Cost { get; init; }

    public required CardType Type { get; init; }

    public CardClass Class { get; init; } = CardClass.Neutral;

    /// <summary>For multi-class cards (Kabal, Goons, Lotus): every class that can use it.</summary>
    public IReadOnlyList<CardClass> Classes { get; init; } = Array.Empty<CardClass>();

    /// <summary>Card set, using HearthstoneJSON names: CORE (Basic), EXPERT1 (Classic), ICECROWN...</summary>
    public string Set { get; init; } = "";

    public Rarity Rarity { get; init; } = Rarity.Free;

    public Race Race { get; init; } = Race.None;

    public int Attack { get; init; }

    /// <summary>Minion health, or hero health for hero cards.</summary>
    public int Health { get; init; }

    public int Durability { get; init; }

    public Keyword Keywords { get; init; }

    public int SpellDamage { get; init; }

    public string Text { get; init; } = "";

    public bool Collectible { get; init; } = true;

    /// <summary>
    /// Whether the engine knows everything this card does. Cards imported from
    /// HearthstoneJSON that have rules text but no behaviour yet are not implemented
    /// and can't be used in games.
    /// </summary>
    public bool IsImplemented { get; init; } = true;

    /// <summary>
    /// For imported data: the card has no rules beyond its stats and keywords,
    /// so it works without a behaviour definition.
    /// </summary>
    public bool IsVanilla { get; init; }

    /// <summary>The card came only from a data file; we have no behaviour definition for it.</summary>
    internal bool IsDataOnly { get; init; }

    /// <summary>
    /// The card came from a behaviour file without stats; it becomes playable once
    /// card data (e.g. a HearthstoneJSON import) is applied.
    /// </summary>
    internal bool IsBehaviourOnly { get; init; }

    /// <summary>
    /// Don't take keywords from card data. For cards whose keyword is conditional
    /// (Southsea Deckhand has Charge only while you have a weapon).
    /// </summary>
    public bool IgnoreDataKeywords { get; init; }

    /// <summary>Behaviour without stats that no card data has been applied to yet.</summary>
    public bool IsAwaitingData => IsBehaviourOnly && !IsImplemented;

    /// <summary>What <see cref="OnPlay"/> targets. None means it has no target.</summary>
    public TargetType Target { get; init; } = TargetType.None;

    /// <summary>Extra restriction on the target ("a Murloc", "a minion with 7 or more Attack").</summary>
    public Filter? TargetFilter { get; init; }

    /// <summary>Spell effects, minion/weapon battlecry or hero power effect.</summary>
    public IReadOnlyList<EffectSpec> OnPlay { get; init; } = Array.Empty<EffectSpec>();

    public IReadOnlyList<EffectSpec> Deathrattle { get; init; } = Array.Empty<EffectSpec>();

    public IReadOnlyList<TriggerSpec> Triggers { get; init; } = Array.Empty<TriggerSpec>();

    public IReadOnlyList<AuraSpec> Auras { get; init; } = Array.Empty<AuraSpec>();

    /// <summary>For hero cards: id of the hero power.</summary>
    public string? HeroPowerId { get; init; }

    public bool HasKeyword(Keyword keyword) => (Keywords & keyword) == keyword;

    /// <summary>Whether a hero of the given class may put this card in a deck.</summary>
    public bool IsUsableBy(CardClass heroClass) =>
        Classes.Count > 0 ? Classes.Contains(heroClass) : Class == CardClass.Neutral || Class == heroClass;

    /// <summary>Whether the card has any behaviour beyond stats and keywords.</summary>
    public bool HasBehaviour =>
        OnPlay.Count > 0 || Deathrattle.Count > 0 || Triggers.Count > 0 || Auras.Count > 0
        || HeroPowerId is not null || Target != TargetType.None;

    // Cards are compared by identity, not by value: two different cards
    // that happen to have the same stats are still different cards.
    public bool Equals(CardDefinition? other) => ReferenceEquals(this, other);

    public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);

    public override string ToString() => $"{Name} ({Cost})";
}

/// <summary>"Whenever X happens, do Y" printed on a card.</summary>
public sealed class TriggerSpec
{
    public required TriggerEvent Event { get; init; }

    public TriggerScope Scope { get; init; } = TriggerScope.Friendly;

    /// <summary>Only for subjects that match ("whenever you summon a Murloc").</summary>
    public Filter? Where { get; init; }

    public required IReadOnlyList<EffectSpec> Effects { get; init; }
}

/// <summary>
/// Ongoing bonus a minion gives while it's in play (Raid Leader), optionally only
/// while a condition holds (Enrage: "while": "damaged").
/// </summary>
public sealed class AuraSpec
{
    public int Attack { get; init; }

    public int Health { get; init; }

    /// <summary>Keywords granted while the aura is active (Southsea Deckhand's Charge).</summary>
    public Keyword Keywords { get; init; }

    public required SelectorSpec To { get; init; }

    public Condition? While { get; init; }
}
