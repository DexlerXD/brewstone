using BrewStone.Engine.Cards;

namespace BrewStone.Engine.Entities;

/// <summary>
/// Anything in the game with an id: cards, minions, heroes.
/// Ids are unique within one game and are what clients refer to
/// when they send actions ("attack 7 with 12").
/// </summary>
public abstract class Entity
{
    public int Id { get; }

    protected Entity(int id)
    {
        Id = id;
    }
}

/// <summary>
/// A card in a deck or in a hand. When a minion card is played,
/// the minion keeps the card's id, like in Hearthstone.
/// </summary>
public sealed class Card : Entity
{
    public CardDefinition Definition { get; }

    public Player Owner { get; }

    public int Cost => Definition.Cost;

    internal Card(int id, CardDefinition definition, Player owner) : base(id)
    {
        Definition = definition;
        Owner = owner;
    }

    public override string ToString() => $"#{Id} {Definition}";
}

/// <summary>
/// Something that has attack and health and can be damaged: a hero or a minion.
/// </summary>
public abstract class Character : Entity
{
    public Player Controller { get; }

    public int Attack { get; internal set; }

    public int MaxHealth { get; internal set; }

    public int Damage { get; internal set; }

    public int Health => MaxHealth - Damage;

    /// <summary>
    /// Health dropped to 0 or below. The character stays in play until
    /// the next death check, exactly like "mortally wounded" in Hearthstone.
    /// </summary>
    public bool IsMortallyWounded => Health <= 0;

    public int AttacksThisTurn { get; internal set; }

    public abstract string Name { get; }

    public abstract bool HasTaunt { get; }

    /// <summary>Can this character attack right now (ignoring targets)?</summary>
    public abstract bool CanAttack { get; }

    protected Character(int id, Player controller) : base(id)
    {
        Controller = controller;
    }

    public override string ToString() => $"#{Id} {Name} {Attack}/{Health}";
}

public sealed class Hero : Character
{
    public override string Name { get; }

    public override bool HasTaunt => false;

    // Heroes have no attack until weapons are implemented.
    public override bool CanAttack => Attack > 0 && AttacksThisTurn == 0 && !IsMortallyWounded;

    internal Hero(int id, Player controller, string name, int health) : base(id, controller)
    {
        Name = name;
        MaxHealth = health;
    }
}

public sealed class Minion : Character
{
    public CardDefinition Definition { get; }

    public Keyword Keywords { get; internal set; }

    /// <summary>True on the turn the minion was summoned.</summary>
    public bool IsSummoningSick { get; internal set; }

    /// <summary>
    /// Global summon order. Used to resolve simultaneous events
    /// (deaths, triggers) in the order Hearthstone does.
    /// </summary>
    public int PlayOrder { get; }

    public override string Name => Definition.Name;

    public override bool HasTaunt => HasKeyword(Keyword.Taunt);

    public override bool CanAttack =>
        Attack > 0
        && AttacksThisTurn == 0
        && !IsMortallyWounded
        && (!IsSummoningSick || HasKeyword(Keyword.Charge));

    internal Minion(int id, Player controller, CardDefinition definition, int playOrder)
        : base(id, controller)
    {
        Definition = definition;
        Attack = definition.Attack;
        MaxHealth = definition.Health;
        Keywords = definition.Keywords;
        PlayOrder = playOrder;
        IsSummoningSick = true;
    }

    public bool HasKeyword(Keyword keyword) => (Keywords & keyword) == keyword;
}
