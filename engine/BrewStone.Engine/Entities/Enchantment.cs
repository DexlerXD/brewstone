using BrewStone.Engine.Cards;

namespace BrewStone.Engine.Entities;

/// <summary>
/// A change an effect made to a minion, hero, weapon or card in hand, remembered with the card it
/// came from so it can be shown like in Hearthstone ("Warleader's buff: +2 Attack"). Only for
/// showing: the stats themselves live in the buff fields.
/// </summary>
public sealed class Enchantment
{
    /// <summary>The card whose effect made the change (for a Hero Power: the Hero Power).</summary>
    public required string SourceCardId { get; init; }

    public int Attack { get; internal set; }

    /// <summary>Health, or Durability for a weapon.</summary>
    public int Health { get; internal set; }

    public Keyword Keywords { get; internal set; }

    /// <summary>Attack set to a value (Humility, Sunkeeper Tarim).</summary>
    public int? SetAttack { get; internal set; }

    public int? SetHealth { get; internal set; }

    /// <summary>Wears off at the end of the turn.</summary>
    public bool ThisTurn { get; init; }

    /// <summary>From an aura: lasts while its source is there.</summary>
    public bool FromAura { get; init; }

    /// <summary>How many times the same card did this (two Murloc Warleaders: 2).</summary>
    public int Count { get; internal set; } = 1;

    internal bool IsEmpty => Attack == 0 && Health == 0 && Keywords == Keyword.None && SetAttack is null && SetHealth is null;

    internal Enchantment Copy() => new()
    {
        SourceCardId = SourceCardId,
        Attack = Attack,
        Health = Health,
        Keywords = Keywords,
        SetAttack = SetAttack,
        SetHealth = SetHealth,
        ThisTurn = ThisTurn,
        FromAura = FromAura,
        Count = Count,
    };
}
