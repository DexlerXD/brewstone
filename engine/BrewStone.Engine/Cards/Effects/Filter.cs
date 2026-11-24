using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Cards.Effects;

/// <summary>
/// "A Murloc", "a minion with 7 or more Attack", "a damaged minion", "a Deathrattle minion"...
/// Used in selectors ("where"), target restrictions, conditions and random card pools.
/// Works both on characters in play and on cards. Every field that is set must match.
///
/// JSON: { "race": "murloc", "minAttack": 7, "keywords": ["taunt"], "damaged": true, ... }
/// </summary>
public sealed class Filter
{
    public Race? Race { get; init; }

    public Race? NotRace { get; init; }

    public CardType? Type { get; init; }

    public CardClass? Class { get; init; }

    public Rarity? Rarity { get; init; }

    public int? Cost { get; init; }

    public int? MinCost { get; init; }

    public int? MaxCost { get; init; }

    public int? Attack { get; init; }

    public int? MinAttack { get; init; }

    public int? MaxAttack { get; init; }

    public int? MinHealth { get; init; }

    public int? MaxHealth { get; init; }

    /// <summary>Exactly this card ("your Silver Hand Recruits").</summary>
    public string? Id { get; init; }

    /// <summary>Must have all of these keywords.</summary>
    public Keyword Keywords { get; init; }
    public Keyword NotKeywords { get; init; }

    public bool? Damaged { get; init; }

    public bool? Frozen { get; init; }

    public bool? HasDeathrattle { get; init; }

    public bool? HasOverload { get; init; }

    /// <summary>Not this card (Ysera Awakens: "except Ysera").</summary>
    public string? NotId { get; init; }

    /// <summary>A minion with a Battlecry (Blubber Baron).</summary>
    public bool? HasBattlecry { get; init; }
    public bool? IsTreant { get; init; }

    /// <summary>A card's printed properties, with Deathrattles already attached in hand.</summary>
    public bool Matches(Card card) => Matches(HasDeathrattle is not null && card.Definition.Deathrattle.Count == 0
        && card.ExtraDeathrattles.FirstOrDefault(e => e.Count > 0) is { } added
            ? card.Definition with { Deathrattle = added } : card.Definition);

    /// <summary>From this set ("UNGORO": a sealed Un'Goro pack).</summary>
    public string? Set { get; init; }

    public bool Matches(Character character) => Matches(character, character.Attack, character.Health);

    /// <summary>Matches with the given Attack and Health instead of the current ones (V15).</summary>
    internal bool Matches(Character character, int attack, int health)
    {
        var minion = character as Minion;
        var definition = minion?.Definition;

        return MatchesRace(definition?.Race ?? Cards.Race.None)
               && (Type is null || Type == (minion is null ? CardType.Hero : CardType.Minion))
               && (Class is null || definition?.Class == Class)
               && (Rarity is null || definition?.Rarity == Rarity)
               && InRange(definition?.Cost ?? 0, Cost, MinCost, MaxCost)
               && InRange(attack, Attack, MinAttack, MaxAttack)
               && (MinHealth is null || health >= MinHealth)
               && (MaxHealth is null || health <= MaxHealth)
               && (Id is null || definition?.Id == Id)
               && (Keywords == Keyword.None || (minion is not null && minion.HasKeyword(Keywords)))
               && (NotKeywords == Keyword.None || minion is null || !minion.HasKeyword(NotKeywords))
               && (Damaged is null || character.IsDamaged == Damaged)
               && (Frozen is null || character.IsFrozen == Frozen)
               && (HasDeathrattle is null || (minion?.Deathrattle.Count > 0) == HasDeathrattle)
               && (HasOverload is null || (definition?.Overload > 0) == HasOverload)
               && (Set is null || definition?.Set == Set)
               && (NotId is null || definition?.Id != NotId)
               && (HasBattlecry is null || (definition?.OnPlay.Count > 0) == HasBattlecry)
               && (IsTreant is null || definition?.IsTreant == IsTreant);
    }

    public bool Matches(CardDefinition card)
    {
        return MatchesRace(card.Race)
               && (Type is null || card.Type == Type)
               && (Class is null || card.Class == Class)
               && (Rarity is null || card.Rarity == Rarity)
               && InRange(card.Cost, Cost, MinCost, MaxCost)
               && InRange(card.Attack, Attack, MinAttack, MaxAttack)
               && (MinHealth is null || card.Health >= MinHealth)
               && (MaxHealth is null || card.Health <= MaxHealth)
               && (Id is null || card.Id == Id)
               && (Keywords == Keyword.None || card.HasKeyword(Keywords))
               && (NotKeywords == Keyword.None || !card.HasKeyword(NotKeywords))
               && (Damaged is null || Damaged == false)
               && (HasDeathrattle is null || (card.Deathrattle.Count > 0) == HasDeathrattle)
               && (HasOverload is null || (card.Overload > 0) == HasOverload)
               && (Set is null || card.Set == Set)
               && (NotId is null || card.Id != NotId)
               && (HasBattlecry is null || (card.Type == CardType.Minion && card.OnPlay.Count > 0) == HasBattlecry)
               && (IsTreant is null || card.IsTreant == IsTreant);
    }

    private bool MatchesRace(Race race)
    {
        // Amalgam-style "All" counts as every race.
        if (Race is { } wanted && race != wanted && race != Cards.Race.All)
            return false;
        if (NotRace is { } unwanted && (race == unwanted || race == Cards.Race.All))
            return false;
        return true;
    }

    private static bool InRange(int value, int? exact, int? min, int? max) =>
        (exact is null || value == exact) && (min is null || value >= min) && (max is null || value <= max);
}

/// <summary>
/// Which characters an effect applies to: a base <see cref="Selector"/>, optionally
/// narrowed by a <see cref="Filter"/> and/or a random pick.
///
/// JSON: "to": "enemyMinions"  or  "to": { "from": "enemyMinions", "where": { "maxAttack": 2 }, "random": 1 }
/// </summary>
public sealed class SelectorSpec
{
    public required Selector From { get; init; }

    public Filter? Where { get; init; }

    /// <summary>Pick this many distinct random characters (that are still alive).</summary>
    public int? Random { get; init; }

    public static implicit operator SelectorSpec(Selector selector) => new() { From = selector };

    public override string ToString() => From.ToString();
}
