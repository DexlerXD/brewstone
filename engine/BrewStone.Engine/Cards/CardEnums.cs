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
    AllCharacters,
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

    /// <summary>After a minion is summoned (resolves after its battlecry).</summary>
    MinionSummoned,

    MinionDied,

    /// <summary>When a spell is cast, before it resolves (Mana Wyrm).</summary>
    SpellCast,

    /// <summary>After a spell has resolved.</summary>
    AfterSpellCast,

    DamageTaken,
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
}
