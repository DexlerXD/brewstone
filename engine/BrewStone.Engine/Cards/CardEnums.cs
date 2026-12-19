namespace BrewStone.Engine.Cards;

// In JSON all enum values are written in camelCase: "anyCharacter", "divineShield"...

public enum CardType
{
    Minion,
    Spell,
    Weapon,
    HeroPower,
    Hero,
}

public enum CardClass
{
    Neutral,
    Druid,
    Hunter,
    Mage,
    Paladin,
    Priest,
    Rogue,
    Shaman,
    Warlock,
    Warrior,
}

public enum Rarity
{
    Free,
    Common,
    Rare,
    Epic,
    Legendary,
}

/// <summary>Minion type ("tribe").</summary>
public enum Race
{
    None,
    Beast,
    Demon,
    Dragon,
    Elemental,
    Mechanical,
    Murloc,
    Pirate,
    Totem,

    /// <summary>Counts as every type (The Curator's Amalgam).</summary>
    All,
}

[Flags]
public enum Keyword
{
    None = 0,
    Taunt = 1 << 0,
    Charge = 1 << 1,
    DivineShield = 1 << 2,
    Windfury = 1 << 3,
    Stealth = 1 << 4,
    Poisonous = 1 << 5,
    Lifesteal = 1 << 6,

    /// <summary>Freezes any character damaged by this.</summary>
    Freeze = 1 << 7,

    CantAttack = 1 << 8,

    /// <summary>Can't be targeted by spells or Hero Powers (Faerie Dragon).</summary>
    Elusive = 1 << 9,

    /// <summary>The spell is a Secret: playing it puts it into the secret zone instead of resolving.</summary>
    Secret = 1 << 10,

    /// <summary>May attack minions while summoning sick (Charge still permits heroes).</summary>
    Rush = 1 << 11,

    /// <summary>Playing this card creates a fresh copy that expires at turn end.</summary>
    Echo = 1 << 12,

    /// <summary>Can be played as a normal minion or merged with a friendly Mech to its left (Boomsday).</summary>
    Magnetic = 1 << 13,
}

/// <summary>
/// What a card the player plays (spell, battlecry, hero power) is allowed to target.
/// </summary>
public enum TargetType
{
    None,
    AnyCharacter,
    AnyMinion,
    EnemyCharacter,
    EnemyMinion,
    FriendlyCharacter,
    FriendlyMinion,
}

/// <summary>
/// Which characters an effect applies to. Unlike <see cref="TargetType"/>,
/// these are picked by the effect itself, not by the player.
/// </summary>
public enum Selector
{
    /// <summary>The target the player chose.</summary>
    Target,

    /// <summary>The minion/hero the effect comes from (the caster's hero for spells).</summary>
    Self,

    /// <summary>For triggers: the character the event happened to.</summary>
    EventSubject,

    FriendlyHero,
    EnemyHero,
    BothHeroes,
    AllCharacters,

    /// <summary>Every character except the source (Baron Geddon, Mad Bomber).</summary>
    AllOtherCharacters,
    AllMinions,
    AllOtherMinions,
    EnemyCharacters,
    EnemyMinions,
    FriendlyCharacters,
    FriendlyMinions,
    OtherFriendlyMinions,

    /// <summary>Minions next to the source minion.</summary>
    Adjacent,

    RandomEnemyMinion,
    RandomEnemyCharacter,
    RandomFriendlyMinion,
    RandomOtherFriendlyMinion,

    /// <summary>During an attack: the attacking character.</summary>
    Attacker,

    /// <summary>During an attack: the character being attacked.</summary>
    Defender,

    /// <summary>The minions next to the chosen target (Meteor, Explosive Shot).</summary>
    AdjacentToTarget,

    /// <summary>During an attack: the minions next to the attacker (Sudden Betrayal).</summary>
    AdjacentToAttacker,

    /// <summary>During an attack: the minions next to the defender (Cave Hydra).</summary>
    AdjacentToDefender,

    /// <summary>The chosen target and the minions next to it (Cone of Cold).</summary>
    TargetAndAdjacent,

    /// <summary>Enemy characters except the chosen target (Swipe).</summary>
    OtherEnemyCharacters,

    /// <summary>The minion summoned most recently (Noble Sacrifice's defender).</summary>
    LastSummoned,

    /// <summary>The chosen target and the caster's hero, affected in one step (Spirit Bomb).</summary>
    TargetAndFriendlyHero,
}

/// <summary>Which player an effect like "draw a card" applies to.</summary>
public enum PlayerSelector
{
    Friendly,
    Enemy,
    Both,
}

public enum TriggerEvent
{
    TurnStart,
    TurnEnd,

    /// <summary>
    /// "After you summon a minion" (Knife Juggler): the After Summon phase, after its Battlecry;
    /// for a minion summoned by an effect, right after that step.
    /// </summary>
    MinionSummoned,

    /// <summary>
    /// "Whenever you summon a minion" (Starving Buzzard, Murloc Tidecaller): the Summon Resolution
    /// Step at the end of the phase it entered play in; for a played minion, before its Battlecry.
    /// </summary>
    Summoned,

    MinionDied,

    /// <summary>When a spell is cast, before it resolves (Mana Wyrm).</summary>
    SpellCast,

    /// <summary>After a spell has resolved.</summary>
    AfterSpellCast,

    DamageTaken,

    /// <summary>
    /// The Attack event (subject: the attacker), once the final defender is known, after every
    /// Proposed Attack: Truesilver Champion, Blessing of Wisdom.
    /// </summary>
    Attack,

    /// <summary>After combat damage (subject: the attacker).</summary>
    AfterAttack,

    /// <summary>A character was healed.</summary>
    Healed,

    /// <summary>A card was played from hand, before it resolves (subject: the card).</summary>
    CardPlayed,

    /// <summary>A card was discarded from hand (subject: the card).</summary>
    Discarded,

    /// <summary>After a minion is played from hand and its battlecry resolved (subject: the minion). Repentance.</summary>
    MinionPlayed,

    /// <summary>A weapon was equipped (subject: the weapon). Mithril Spellstone.</summary>
    WeaponEquipped,

    /// <summary>A Secret was revealed (subject: the secret card). Eaglehorn Bow.</summary>
    SecretRevealed,

    /// <summary>A card was drawn (subject: the card).</summary>
    CardDrawn,

    /// <summary>A minion lost Divine Shield (subject: the minion).</summary>
    DivineShieldLost,

    /// <summary>The Attack event (subject: the defender). See <see cref="Attack"/>.</summary>
    Attacked,

    /// <summary>
    /// A Proposed Attack (subject: the attacker), in the Combat Preparation phase: triggers that can
    /// change the defender or stop the attack (Freezing Trap, Noble Sacrifice). A changed defender
    /// makes a new Proposed Attack.
    /// </summary>
    ProposedAttack,

    /// <summary>A Proposed Attack (subject: the proposed defender): Explosive Trap, Misdirection, Ice Barrier.</summary>
    ProposedAttacked,

    /// <summary>
    /// The start of a spell's Spell Text phase (subject: the spell), after every "whenever you cast
    /// a spell" trigger; not for a countered spell. Spellbender changes the target here.
    /// </summary>
    SpellText,

    /// <summary>
    /// Your hero is about to take fatal damage (Ice Block). Only Secrets can listen to it,
    /// and it resolves immediately, before the damage.
    /// </summary>
    FatalDamage,

    /// <summary>A character was frozen (subject: the character). Moorabi.</summary>
    Frozen,

    /// <summary>A weapon was destroyed (subject: the weapon). Grave Shambler.</summary>
    WeaponDestroyed,

    /// <summary>A hero gained armor (subject: the hero; amount: the armor). Lesser Jasper Spellstone.</summary>
    ArmorGained,

    /// <summary>After a hand play has resolved, including its deaths, and has entered turn history.</summary>
    AfterCardPlayed,

    /// <summary>A card was shuffled into a deck; cause identifies the player doing the shuffling.</summary>
    CardShuffled,

    /// <summary>The After Play phase of a hand play, together with MinionPlayed or AfterSpellCast.</summary>
    AfterPlay,

    /// <summary>Source-specific listener on a damage event with excess lethal damage.</summary>
    Overkill,
    HeroPowerKilledMinion,
}

/// <summary>
/// Whose events a trigger listens to, relative to the trigger's owner.
/// The "...Minion" variants ignore heroes ("whenever a friendly minion takes damage").
/// </summary>
public enum TriggerScope
{
    Self,
    Friendly,
    OtherFriendly,
    Enemy,
    Any,
    OtherAny,
    FriendlyMinion,
    OtherFriendlyMinion,
    EnemyMinion,
    AnyMinion,

    /// <summary>Only your hero ("when you take damage").</summary>
    FriendlyHero,
}

/// <summary>A trigger's place among the triggers of its player answering one event.</summary>
public enum TriggerPriority
{
    /// <summary>By the order of play (Advanced rulebook, Rule 2a).</summary>
    Normal,

    /// <summary>After all of the player's other triggers (E1: Redemption).</summary>
    Last,
}
