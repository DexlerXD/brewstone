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

    /// <summary>Overload: this many of your mana crystals are locked next turn.</summary>
    public int Overload { get; init; }

    /// <summary>Armor a hero card gives when played (Death Knights).</summary>
    public int Armor { get; init; }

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

    /// <summary>The card only takes a target while this holds (SI:7 Agent: "if": "combo").</summary>
    public Effects.Condition? TargetIf { get; init; }

    /// <summary>Spell effects, minion/weapon battlecry or hero power effect.</summary>
    public IReadOnlyList<EffectSpec> OnPlay { get; init; } = Array.Empty<EffectSpec>();

    public IReadOnlyList<EffectSpec> Deathrattle { get; init; } = Array.Empty<EffectSpec>();

    public IReadOnlyList<TriggerSpec> Triggers { get; init; } = Array.Empty<TriggerSpec>();

    /// <summary>
    /// Choose One: ids of the option cards. The player picks one when playing the card, and
    /// that option's target and effects are used instead of the card's own.
    /// </summary>
    public IReadOnlyList<string> ChooseOne { get; init; } = Array.Empty<string>();

    /// <summary>Triggers that work while the card is in its owner's hand (Spellstones).</summary>
    public IReadOnlyList<TriggerSpec> HandTriggers { get; init; } = Array.Empty<TriggerSpec>();

    /// <summary>The card is cast as soon as it is drawn (Spider Ambush!).</summary>
    public bool CastWhenDrawn { get; init; }

    /// <summary>Triggers that work while the card is in its owner's deck (Patches the Pirate).</summary>
    public IReadOnlyList<TriggerSpec> DeckTriggers { get; init; } = Array.Empty<TriggerSpec>();

    public IReadOnlyList<AuraSpec> Auras { get; init; } = Array.Empty<AuraSpec>();

    /// <summary>Effects when this card is discarded from hand (Silverware Golem).</summary>
    public IReadOnlyList<EffectSpec> OnDiscard { get; init; } = Array.Empty<EffectSpec>();

    /// <summary>Changes to this card's own cost while it's in hand (giants, "costs (0) if...").</summary>
    public IReadOnlyList<CostModifierSpec> CostModifiers { get; init; } = Array.Empty<CostModifierSpec>();

    /// <summary>Changes to the cost of cards in hand while this minion is in play (Summoning Portal).</summary>
    public IReadOnlyList<CostAuraSpec> CostAuras { get; init; } = Array.Empty<CostAuraSpec>();

    /// <summary>For hero cards: id of the hero power.</summary>
    public string? HeroPowerId { get; init; }

    public bool HasKeyword(Keyword keyword) => (Keywords & keyword) == keyword;

    /// <summary>Whether a hero of the given class may put this card in a deck.</summary>
    public bool IsUsableBy(CardClass heroClass) =>
        Classes.Count > 0 ? Classes.Contains(heroClass) : Class == CardClass.Neutral || Class == heroClass;

    /// <summary>Whether the card has any behaviour beyond stats and keywords.</summary>
    public bool HasBehaviour =>
        OnPlay.Count > 0 || Deathrattle.Count > 0 || Triggers.Count > 0 || HandTriggers.Count > 0 || DeckTriggers.Count > 0 || Auras.Count > 0
        || ChooseOne.Count > 0
        || OnDiscard.Count > 0 || CostModifiers.Count > 0 || CostAuras.Count > 0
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

    /// <summary>
    /// Only when whatever caused the event (the damage source) belongs to this player,
    /// relative to the trigger's owner: "damage from your own cards" is "by": "friendly".
    /// </summary>
    public PlayerSelector? By { get; init; }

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

/// <summary>What a cost modifier counts ("costs (1) less for each ...").</summary>
public enum CostCounter
{
    /// <summary>Flat change, applied once.</summary>
    None,

    /// <summary>Other cards in your hand (Mountain Giant).</summary>
    OtherCardsInHand,

    /// <summary>Minions in play on both sides (Sea Giant).</summary>
    Minions,

    /// <summary>Damage your hero has taken (Molten Giant).</summary>
    HeroDamage,

    /// <summary>Spells you've cast this game (Arcane Giant).</summary>
    SpellsCastThisGame,

    /// <summary>Your weapon's attack (Dread Corsair).</summary>
    WeaponAttack,

    /// <summary>Minions your opponent has in play.</summary>
    EnemyMinions,

    /// <summary>Your minions in play (that match "where"; Crystal Lion: your Silver Hand Recruits).</summary>
    FriendlyMinions,

    /// <summary>Your other minions in play (Frostwolf Warlord).</summary>
    OtherFriendlyMinions,

    /// <summary>Your weapon's durability.</summary>
    WeaponDurability,

    /// <summary>Secrets you've played this game (Kabal Crystal Runner).</summary>
    SecretsPlayedThisGame,

    /// <summary>The attack of the minion the effect comes from (Rat Pack).</summary>
    SelfAttack,

    /// <summary>Other cards you played this turn (Edwin VanCleef).</summary>
    CardsPlayedThisTurn,

    /// <summary>Cards from another class you played this game (Obsidian Shard).</summary>
    OtherClassCardsPlayed,

    /// <summary>Your minions summoned this game that match "where" (Thing from Below: Totems).</summary>
    SummonedThisGame,

    /// <summary>Mana crystals you Overloaded this game (Snowfury Giant).</summary>
    OverloadedThisGame,
}

/// <summary>
/// A change to a card's own cost while it's in hand:
/// { "amount": -1, "per": "otherCardsInHand" } or { "setTo": 0, "if": ... }.
/// </summary>
public sealed class CostModifierSpec
{
    public int Amount { get; init; }

    public CostCounter Per { get; init; } = CostCounter.None;

    /// <summary>For "per": "friendlyMinions": only count these.</summary>
    public Filter? Where { get; init; }

    /// <summary>The card costs exactly this much (when the condition holds).</summary>
    public int? SetTo { get; init; }

    public Effects.Condition? If { get; init; }
}

/// <summary>
/// While the minion is in play, cards in hand matching the filter cost more or less:
/// { "amount": -2, "where": { "type": "minion" }, "minimum": 1 } (Summoning Portal).
/// </summary>
public sealed class CostAuraSpec
{
    public required int Amount { get; init; }

    public Filter? Where { get; init; }

    /// <summary>Whose cards: friendly (default), enemy or both.</summary>
    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    /// <summary>A reduction can't bring the cost below this.</summary>
    public int Minimum { get; init; }

    /// <summary>The cards cost exactly this (Cloaked Huntress: your Secrets cost (0)).</summary>
    public int? SetTo { get; init; }
}
