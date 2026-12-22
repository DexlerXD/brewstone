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

    internal bool HasImportedData { get; init; }

    /// <summary>
    /// Don't take keywords from card data. For cards whose keyword is conditional
    /// (Southsea Deckhand has Charge only while you have a weapon).
    /// </summary>
    public bool IgnoreDataKeywords { get; init; }

    /// <summary>Behaviour without stats that no card data has been applied to yet.</summary>
    public bool IsAwaitingData => IsBehaviourOnly && !HasImportedData;

    /// <summary>What <see cref="OnPlay"/> targets. None means it has no target.</summary>
    public TargetType Target { get; init; } = TargetType.None;

    /// <summary>Extra restriction on the target ("a Murloc", "a minion with 7 or more Attack").</summary>
    public Filter? TargetFilter { get; init; }

    /// <summary>The card only takes a target while this holds (SI:7 Agent: "if": "combo").</summary>
    public Effects.Condition? TargetIf { get; init; }

    /// <summary>Optional visible activation condition for scripted play effects.</summary>
    public Effects.Condition? HighlightIf { get; init; }

    /// <summary>Spell effects, minion/weapon battlecry or hero power effect.</summary>
    public IReadOnlyList<EffectSpec> OnPlay { get; init; } = Array.Empty<EffectSpec>();

    public IReadOnlyList<EffectSpec> Deathrattle { get; init; } = Array.Empty<EffectSpec>();

    public IReadOnlyList<TriggerSpec> Triggers { get; init; } = Array.Empty<TriggerSpec>();

    /// <summary>
    /// Choose One: ids of the option cards. The player picks one when playing the card, and
    /// that option's target and effects are used instead of the card's own.
    /// </summary>
    public IReadOnlyList<string> ChooseOne { get; init; } = Array.Empty<string>();

    /// <summary>
    /// What a Choose One card does when both options are chosen (Fandral Staghelm), if that isn't
    /// simply both options one after the other: a minion that transforms itself becomes one combined
    /// form (Druid of the Claw → a 4/6 with Charge and Taunt), not one form and then the other.
    /// </summary>
    public IReadOnlyList<Effects.EffectSpec> ChooseBoth { get; init; } = Array.Empty<Effects.EffectSpec>();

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

    /// <summary>Quest: progress towards a goal, then the reward goes to your hand (Un'Goro quests).</summary>
    public QuestSpec? Quest { get; init; }

    /// <summary>Can't be played at all; it only turns into other cards (Shifting Scroll).</summary>
    public bool Unplayable { get; init; }

    /// <summary>What must be on the board to play the card at all (Forked Lightning: two enemy minions).</summary>
    public PlayRequirements? Requires { get; init; }

    /// <summary>The minion enters play dormant (The Darkness).</summary>
    public bool StartsDormant { get; init; }

    /// <summary>Rules for the whole player while this minion is in play (Fandral, Auchenai, Prophet Velen...).</summary>
    public IReadOnlyList<PlayerFlag> PlayerAuras { get; init; } = Array.Empty<PlayerFlag>();

    /// <summary>Silithid Swarmer: can only attack if your hero attacked this turn.</summary>
    public bool AttacksOnlyAfterHero { get; init; }
    public bool AttacksOnlyAfterSpell { get; init; }
    public int SpellDamageWhileDamaged { get; init; }

    /// <summary>For forms whose printed Spell Damage is missing from the imported tags.</summary>
    internal int FallbackSpellDamage { get; init; }
    public bool InterceptsAdjacentDamage { get; init; }
    public bool IsTreant { get; init; }
    public bool CopiesLastMinionPlayed { get; init; }
    public bool DiscountsDeathrattlesWithDoom { get; init; }
    public IReadOnlyList<string> RotatingHeroPowers { get; init; } = Array.Empty<string>();
    public string? StartingDeckPool { get; init; }

    /// <summary>Lightspawn: attack is always equal to health.</summary>
    public bool AttackEqualsHealth { get; init; }

    /// <summary>Only its controller can target it with spells and Hero Powers (Shimmering Courser).</summary>
    public bool ElusiveToEnemies { get; init; }

    /// <summary>Printed Stealth expires at the start of the controller's next turn.</summary>
    public bool TemporaryStealth { get; init; }

    /// <summary>Weapons: the hero can attack any number of times per turn (Fool's Bane).</summary>
    public bool UnlimitedAttacks { get; init; }

    /// <summary>Weapons: the hero can't attack heroes with it (Fool's Bane, Bladed Gauntlet).</summary>
    public bool CantAttackHeroes { get; init; }

    /// <summary>Weapons: attacking a minion costs 1 Attack instead of 1 Durability (Gorehowl).</summary>
    public bool LoseAttackVsMinions { get; init; }

    /// <summary>Weapons: remembers the minions it kills (Frostmourne), even on the attack that breaks it.</summary>
    public bool RemembersKills { get; init; }

    /// <summary>Weapons: keeps its attack bonuses and keywords when it goes back to the hand or deck (Kingsbane).</summary>
    public bool KeepsEnchantments { get; init; }

    /// <summary>Weapons: attack equals your hero's Armor (Bladed Gauntlet).</summary>
    public bool AttackFromArmor { get; init; }

    /// <summary>While in hand, turns into a random matching card every turn (Shifter Zerus, Molten Blade).</summary>
    public bool MimicsEnemyHand { get; init; }

    public Effects.Filter? ShiftsInHand { get; init; }

    /// <summary>On entering the hand, becomes one of these cards (Unidentified Maul).</summary>
    public IReadOnlyList<string> IdentifyInHand { get; init; } = Array.Empty<string>();

    /// <summary>Effects when the game starts, for this card in the starting deck (Prince Malchezaar).</summary>
    public IReadOnlyList<EffectSpec> StartOfGame { get; init; } = Array.Empty<EffectSpec>();

    public bool HasKeyword(Keyword keyword) => (Keywords & keyword) == keyword;

    /// <summary>Whether a hero of the given class may put this card in a deck.</summary>
    public bool IsUsableBy(CardClass heroClass) =>
        Classes.Count > 0 ? Classes.Contains(heroClass) : Class == CardClass.Neutral || Class == heroClass;

    /// <summary>Whether the card has any behaviour beyond stats and keywords.</summary>
    public bool HasBehaviour =>
        OnPlay.Count > 0 || Deathrattle.Count > 0 || Triggers.Count > 0 || HandTriggers.Count > 0 || DeckTriggers.Count > 0 || Auras.Count > 0
        || SpellDamageWhileDamaged != 0 || InterceptsAdjacentDamage || ChooseOne.Count > 0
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

    /// <summary>Only when the cause is the trigger's owner itself ("whenever this minion deals damage").</summary>
    public bool ByThis { get; init; }

    /// <summary>Only when a card caused it, not a Hero Power (Amethyst Spellstone: Life Tap doesn't count).</summary>
    public bool ByCard { get; init; }

    /// <summary>Only when the cause matches ("whenever your spells deal damage": { "type": "spell" }).</summary>
    public Filter? CauseWhere { get; init; }

    /// <summary>
    /// The trigger condition: checked right before the trigger resolves, not when it is queued
    /// (Advanced rulebook, "Trigger conditions and Queuing conditions"). A Secret whose "if" fails
    /// stays hidden (Spellbender only for spells cast on minions while there is room).
    /// </summary>
    public Condition? If { get; init; }

    /// <summary>
    /// A queuing condition, an exception to the rules (E13: Redemption, Getaway Kodo, Alarm-o-Bot):
    /// checked when the trigger would be queued, and again right before it resolves. A trigger
    /// that didn't queue doesn't resolve even if the condition becomes true later.
    /// </summary>
    public Condition? QueueIf { get; init; }

    /// <summary>
    /// Priority in the queue, an exception to the rules (E1: Redemption resolves after the other
    /// triggers of its player). The dominant player still comes first.
    /// </summary>
    public TriggerPriority Priority { get; init; }

    /// <summary>
    /// Which exception to the rules the trigger is ("E1, E13"); required with
    /// <see cref="QueueIf"/> and <see cref="Priority"/>, so every exception has a reason.
    /// </summary>
    public string? Exception { get; init; }

    /// <summary>The trigger works while the minion is dormant, and only then (Sherazin's seed, Nether Portal).</summary>
    public bool WhileDormant { get; init; }

    public required IReadOnlyList<EffectSpec> Effects { get; init; }
}

/// <summary>
/// What a card needs to be played, like Hearthstone's play requirements: without it the card
/// isn't playable (it doesn't just fizzle).
/// </summary>
public sealed class PlayRequirements
{
    /// <summary>At least this many enemy minions (Forked Lightning, Cleave, Multi-Shot: 2; Deadly Shot: 1).</summary>
    public int EnemyMinions { get; init; }

    /// <summary>At least this many minions on both sides together (Brawl: 2).</summary>
    public int Minions { get; init; }

    /// <summary>You have a weapon equipped (Deadly Poison, Blade Flurry).</summary>
    public bool Weapon { get; init; }
}

/// <summary>A quest's goal and reward ("Summon 7 Deathrattle minions. Reward: Amara").</summary>
public sealed class QuestSpec
{
    public required int Goal { get; init; }

    public required string RewardId { get; init; }
}

/// <summary>Rules a minion in play sets for its controller (or, where noted, for everyone).</summary>
public enum PlayerFlag
{
    /// <summary>Choose One cards and powers have both effects (Fandral Staghelm).</summary>
    ChooseBoth,

    /// <summary>Your hero is Immune during your turn (Violet Illusionist).</summary>
    HeroImmuneOnYourTurn,

    /// <summary>Your weapon doesn't lose durability during your turn (Runeforge Haunter).</summary>
    WeaponKeepsDurability,

    /// <summary>Your hero can't be targeted by spells or Hero Powers (Kobold Monk).</summary>
    HeroElusive,

    /// <summary>Nobody can use their Hero Power (Mindbreaker; affects both players).</summary>
    HeroPowersDisabled,

    /// <summary>Your end of turn effects trigger twice (Drakkari Enchanter).</summary>
    EndOfTurnTwice,

    /// <summary>Double the damage and healing of your spells and Hero Power (Prophet Velen; stacks).</summary>
    DoubleSpellAndPower,

    /// <summary>Your healing deals damage instead (Auchenai Soulpriest, Embrace the Shadow).</summary>
    HealingDamages,

    /// <summary>Your Hero Power also Freezes its target (Ice Walker).</summary>
    HeroPowerFreezes,

    /// <summary>All targets are chosen randomly (Mayor Noggenfogger; affects both players).</summary>
    RandomTargets,

    /// <summary>Your minions can't go below 1 Health (Commanding Shout, this turn).</summary>
    MinionsSurvive,

    /// <summary>Glinda Crowskin: minions in your hand have Echo.</summary>
    HandMinionsHaveEcho,

    /// <summary>Clockwork Automaton: double only Hero Power damage and healing; stacks.</summary>
    DoubleHeroPower,
    HeroPowerHitsAdjacent,
    DoubleMinionBattlecriesAndCombos,
    NewlySummonedRushImmune,
    SpellsHitAdjacent,
    DoubleHealing,
    DoubleDeathrattles,
    SpellLifesteal,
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

    /// <summary>Multiply the bonus by a count (Blood-Queen Lana'thel: per card discarded this game).</summary>
    public CostCounter Per { get; init; } = CostCounter.None;

    public Filter? PerWhere { get; init; }

    /// <summary>Attack bonus for the controller's weapon (Spiteful Smith's Enrage, Spirit Claws).</summary>
    public int WeaponAttack { get; init; }
}

/// <summary>What a cost modifier counts ("costs (1) less for each ...").</summary>
public enum CostCounter
{
    /// <summary>Flat change, applied once.</summary>
    None,

    /// <summary>Other cards in your hand (Mountain Giant).</summary>
    OtherCardsInHand,

    /// <summary>Cards in the opposing hand (Witchwood Grizzly).</summary>
    EnemyCardsInHand,

    /// <summary>Minions in play on both sides (Sea Giant).</summary>
    Minions,

    /// <summary>Damage your hero has taken (Molten Giant).</summary>
    HeroDamage,

    /// <summary>Spells you've cast this game (Arcane Giant).</summary>
    SpellsCastThisGame,
    ManaSpentOnSpells,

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

    /// <summary>Cards you discarded this game (Blood-Queen Lana'thel).</summary>
    DiscardedThisGame,

    /// <summary>Cards you played last turn that match "where" (Ozruk: Elementals).</summary>
    PlayedLastTurn,

    /// <summary>Minions that died this turn, on both sides (Wicked Skeleton).</summary>
    MinionsDiedThisTurn,

    /// <summary>Your hero's Armor.</summary>
    Armor,
    FriendlyDeaths,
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

    /// <summary>Only until the player plays a matching card this turn (Pint-Sized Summoner).</summary>
    public bool FirstEachTurn { get; init; }
}
