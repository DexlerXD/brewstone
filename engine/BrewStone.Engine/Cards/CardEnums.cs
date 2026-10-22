namespace BrewStone.Engine.Cards;

public enum CardType
{
    Minion,
    Spell,
    HeroPower,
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

[Flags]
public enum Keyword
{
    None = 0,
    Taunt = 1 << 0,
    Charge = 1 << 1,
}

/// <summary>
/// What a card (spell, battlecry, hero power) is allowed to target.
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
