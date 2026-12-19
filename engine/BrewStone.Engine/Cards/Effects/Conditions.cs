using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Cards.Effects;

/// <summary>
/// A yes/no question about the game state, used by "if" on effects and "while" on auras.
/// JSON forms are listed in CardLoader.ParseCondition and docs/cards.md.
/// </summary>
public abstract class Condition
{
    public abstract bool IsMet(EffectContext context);

    internal virtual bool UsesTarget => false;
}

/// <summary>"eventWasRightmost": the played card was rightmost before leaving the hand.</summary>
public sealed class EventWasRightmostCondition : Condition
{
    public override bool IsMet(EffectContext context) => context.EventSubject is Card { WasRightmostWhenPlayed: true };
}

/// <summary>"targetDied": the chosen target is dead (Mortal Coil).</summary>
public sealed class TargetDiedCondition : Condition
{
    public override bool IsMet(EffectContext context) => context.Target is { IsMortallyWounded: true };

    internal override bool UsesTarget => true;
}

/// <summary>
/// {"target": { filter }}: the chosen target matches ("if it's a Beast, draw a card").
/// With "friendly": true / false it must also be yours / the opponent's (Demonfire).
/// </summary>
public sealed class TargetMatchesCondition : Condition
{
    public required Filter Filter { get; init; }

    public bool? Friendly { get; init; }

    public override bool IsMet(EffectContext context) =>
        context.Target is { } target
        && Filter.Matches(target)
        && (Friendly is null || (target.Controller == context.Controller) == Friendly);

    internal override bool UsesTarget => true;
}

/// <summary>"hasWeapon" / "enemyHasWeapon".</summary>
public sealed class HasWeaponCondition : Condition
{
    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    public override bool IsMet(EffectContext context) => context.Players(Player).Any(p => p.Weapon is not null);
}

/// <summary>"isEnemyTurn" / "isMyTurn".</summary>
public sealed class TurnCondition : Condition
{
    public bool EnemyTurn { get; init; }

    public override bool IsMet(EffectContext context) =>
        (context.Game.CurrentPlayer != context.Controller) == EnemyTurn;
}

/// <summary>"damaged": the source minion is damaged (Enrage).</summary>
public sealed class SelfDamagedCondition : Condition
{
    public override bool IsMet(EffectContext context) => context.Source is Character { IsDamaged: true };
}

/// <summary>{"holding": { filter }}: a card in your hand matches ("if you're holding a Dragon").</summary>
public sealed class HoldingCondition : Condition
{
    public required Filter Filter { get; init; }
    public bool CurrentCost { get; init; }
    public bool? StartedInDeck { get; init; }
    public IReadOnlyList<CardClass> NotClasses { get; init; } = Array.Empty<CardClass>();

    public override bool IsMet(EffectContext context) =>
        context.Controller.Hand.Any(card => card != context.Source
            && (StartedInDeck is null || card.StartedInDeck == StartedInDeck)
            && !NotClasses.Contains(card.Definition.Class)
            && Filter.Matches(CurrentCost ? card.Definition with { Cost = context.Game.GetCost(card) } : card.Definition));
}

/// <summary>
/// {"control": { filter, "min": 2, "other": true }} — you control at least N minions that match;
/// {"enemyControls": { ..., "min": 4 }} — the same for the opponent.
/// </summary>
public sealed class ControlCondition : Condition
{
    public Filter? Filter { get; init; }

    public int Min { get; init; } = 1;

    /// <summary>Don't count the source minion itself.</summary>
    public bool Other { get; init; }

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    public override bool IsMet(EffectContext context)
    {
        var count = context.Players(Player)
            .SelectMany(p => p.Board)
            .Count(m => (!Other || m != context.Source) && (Filter is null || Filter.Matches(m)));
        return count >= Min;
    }
}

/// <summary>{"playedLastTurn": { filter }}: you played a matching card on your previous turn (Elementals).</summary>
public sealed class PlayedLastTurnCondition : Condition
{
    public required Filter Filter { get; init; }

    public override bool IsMet(EffectContext context) =>
        context.Controller.CardsPlayedLastTurn.Any(Filter.Matches);
}

/// <summary>{"handSize": { "player": "enemy", "min": 6 }} or with "max".</summary>
public sealed class HandSizeCondition : Condition
{
    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    public int? Min { get; init; }

    public int? Max { get; init; }

    public override bool IsMet(EffectContext context) =>
        context.Players(Player).All(p => (Min is null || p.Hand.Count >= Min) && (Max is null || p.Hand.Count <= Max));
}

/// <summary>{"not": condition}</summary>
public sealed class NotCondition : Condition
{
    public required Condition Inner { get; init; }

    public override bool IsMet(EffectContext context) => !Inner.IsMet(context);

    internal override bool UsesTarget => Inner.UsesTarget;
}

/// <summary>{"heroHealth": { "max": 15 }}: your hero's health is in range (Hooked Reaver).</summary>
public sealed class HeroHealthCondition : Condition
{
    public int? Min { get; init; }

    public int? Max { get; init; }

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    public override bool IsMet(EffectContext context) =>
        context.Players(Player).All(p => (Min is null || p.Hero.Health >= Min) && (Max is null || p.Hero.Health <= Max));
}

/// <summary>{"discardedThisGame": { filter, "min": 1 }} — not printed often, but handy for custom cards.</summary>
public sealed class DiscardedCondition : Condition
{
    public Filter? Filter { get; init; }

    public int Min { get; init; } = 1;

    public override bool IsMet(EffectContext context) =>
        context.Controller.Discarded.Count(c => Filter is null || Filter.Matches(c)) >= Min;
}

/// <summary>"noDuplicatesInDeck": your deck has no two copies of any card (Krul the Unshackled; empty counts).</summary>
public sealed class NoDuplicatesCondition : Condition
{
    public override bool IsMet(EffectContext context)
    {
        var deck = context.Controller.Deck;
        return deck.Select(c => c.Definition.Id).Distinct().Count() == deck.Count;
    }
}

public enum CostParity { Even = 0, Odd = 1 }

/// <summary>Printed costs in the remaining deck, or the original deck before start effects/draws.</summary>
public sealed class DeckCostParityCondition : Condition
{
    public CostParity Parity { get; init; }
    public bool Starting { get; init; }

    public override bool IsMet(EffectContext context)
    {
        var cards = Starting ? context.Controller.StartingDeck
            : context.Controller.Deck.Select(c => c.Definition);
        return cards.All(c => c.Cost % 2 == (int)Parity);
    }
}

/// <summary>"combo": you played another card earlier this turn.</summary>
public sealed class ComboCondition : Condition
{
    public override bool IsMet(EffectContext context) => context.Controller.CardsPlayedThisTurn.Count > 0;
}

/// <summary>"hasSecret" / {"secrets": { "min": 1 }}: you have an active Secret.</summary>
public sealed class HasSecretCondition : Condition
{
    public int Min { get; init; } = 1;

    public override bool IsMet(EffectContext context) => context.Controller.Secrets.Count >= Min;
}

/// <summary>"overloaded": you have locked or pending Overload.</summary>
public sealed class OverloadedCondition : Condition
{
    public override bool IsMet(EffectContext context) =>
        context.Controller.Overload > 0 || context.Controller.LockedMana > 0;
}

/// <summary>{"armor": { "min": 3 }}: your hero's armor is in range (Ironwood Golem).</summary>
public sealed class ArmorCondition : Condition
{
    public int? Min { get; init; }

    public int? Max { get; init; }

    public override bool IsMet(EffectContext context)
    {
        var armor = context.Controller.Hero.Armor;
        return (Min is null || armor >= Min) && (Max is null || armor <= Max);
    }
}

/// <summary>{"manaCrystals": { "min": 10 }}: how many mana crystals you have (Wild Growth at 10).</summary>
public sealed class ManaCrystalsCondition : Condition
{
    public int? Min { get; init; }

    public int? Max { get; init; }

    public override bool IsMet(EffectContext context)
    {
        var crystals = context.Controller.MaxMana;
        return (Min is null || crystals >= Min) && (Max is null || crystals <= Max);
    }
}

/// <summary>{"self": { filter }}: the source minion matches (Meanstreet Marshal: "if this has 2 or more Attack").</summary>
public sealed class SelfMatchesCondition : Condition
{
    public required Filter Filter { get; init; }

    public override bool IsMet(EffectContext context) => context.Source is Character self && Filter.Matches(self);
}

/// <summary>{"deckHasNo": { "cost": 2 }}: no card in your deck matches (Prince Keleseth).</summary>
public sealed class DeckHasNoCondition : Condition
{
    public required Filter Filter { get; init; }

    public override bool IsMet(EffectContext context) =>
        !context.Controller.Deck.Any(c => Filter.Matches(c.Definition));
}

/// <summary>{"playedThisTurn": { "type": "spell", "minCost": 5 }}: you played a matching card this turn (Arcane Tyrant).</summary>
public sealed class PlayedThisTurnCondition : Condition
{
    public required Filter Filter { get; init; }

    public PlayerSelector Player { get; init; } = PlayerSelector.Friendly;

    public int Min { get; init; } = 1;

    public int? Max { get; init; }

    public override bool IsMet(EffectContext context)
    {
        var count = context.Players(Player).Sum(p => p.CardsPlayedThisTurn.Count(Filter.Matches));
        return count >= Min && (Max is null || count <= Max);
    }
}

/// <summary>{"chance": 50}: true that percent of the time (Nat Pagle).</summary>
public sealed class ChanceCondition : Condition
{
    public required int Percent { get; init; }

    public override bool IsMet(EffectContext context) => context.Game.Rng.Next(100) < Percent;
}

/// <summary>"enemyFrozen": an enemy character is Frozen (Coldwraith, Cryomancer).</summary>
public sealed class EnemyFrozenCondition : Condition
{
    public override bool IsMet(EffectContext context) => context.Controller.Opponent.Characters.Any(c => c.IsFrozen);
}

/// <summary>{"all": [ condition, condition ]}: every condition holds.</summary>
public sealed class AllCondition : Condition
{
    public required IReadOnlyList<Condition> Conditions { get; init; }

    public override bool IsMet(EffectContext context) => Conditions.All(c => c.IsMet(context));

    internal override bool UsesTarget => Conditions.Any(c => c.UsesTarget);
}

/// <summary>{"weaponAttack": { "min": 3 }}: your weapon's attack is in range (Luckydo Buccaneer). False without a weapon.</summary>
public sealed class WeaponAttackCondition : Condition
{
    public int? Min { get; init; }

    public int? Max { get; init; }

    public override bool IsMet(EffectContext context) =>
        context.Controller.Weapon is { } weapon
        && (Min is null || weapon.Attack >= Min)
        && (Max is null || weapon.Attack <= Max);
}

/// <summary>"defenderDied": in "after this attacks" triggers, the attacked character is dead (Lotus Assassin).</summary>
public sealed class DefenderDiedCondition : Condition
{
    public override bool IsMet(EffectContext context) => context.Game.CurrentAttack is { Defender.IsMortallyWounded: true };
}

/// <summary>"attackedMinion" / "attackedHero": what the attack being resolved was against.</summary>
public sealed class AttackedCondition : Condition
{
    public bool Hero { get; init; }

    public override bool IsMet(EffectContext context) =>
        context.Game.CurrentAttack is { } attack && (attack.Defender is Hero) == Hero;
}

/// <summary>"selfAlive": the source is still alive ("attacks a minion and survives").</summary>
public sealed class SelfAliveCondition : Condition
{
    public override bool IsMet(EffectContext context) =>
        context.Source is Character { IsMortallyWounded: false } self && Game.IsInPlay(self);
}

/// <summary>"heroHealedThisTurn": your hero was healed this turn (Happy Ghoul).</summary>
public sealed class HeroHealedThisTurnCondition : Condition
{
    public override bool IsMet(EffectContext context) => context.Controller.HeroHealedThisTurn;
}

/// <summary>"hasSpellDamage": you have Spell Damage (Spirit Claws).</summary>
public sealed class HasSpellDamageCondition : Condition
{
    public override bool IsMet(EffectContext context) => context.Controller.SpellDamage > 0;
}

/// <summary>{"cthun": { "minAttack": 10 }}: your C'Thun has at least this much Attack (wherever it is).</summary>
public sealed class CthunCondition : Condition
{
    public int MinAttack { get; init; }

    public override bool IsMet(EffectContext context) => context.Game.CthunAttack(context.Controller) >= MinAttack;
}

/// <summary>{"died": { "id": "OG_280" }}: one of your minions that matches died this game (Doomcaller).</summary>
public sealed class DiedCondition : Condition
{
    public required Filter Filter { get; init; }

    public override bool IsMet(EffectContext context) => context.Controller.Graveyard.Any(Filter.Matches);
}

/// <summary>
/// {"castOn": { "friendly": true, "type": "minion" }}: in spell triggers, the spell was cast on a matching
/// character. {"castOn": { "self": true }}: on the trigger's owner (The Voraxx).
/// </summary>
public sealed class CastOnCondition : Condition
{
    public Filter? Filter { get; init; }

    public bool? Friendly { get; init; }

    public bool Self { get; init; }

    public override bool IsMet(EffectContext context) =>
        context.EventSubject is Card { CastOn: { } target }
        && (!Self || target == context.Source)
        && (Filter is null || Filter.Matches(target))
        && (Friendly is null || (target.Controller == context.Controller) == Friendly);
}

/// <summary>"started in deck": the event's card started in its owner's deck (Open the Waygate counts the others).</summary>
public sealed class EventStartedInDeckCondition : Condition
{
    public override bool IsMet(EffectContext context) => context.EventSubject is Card { StartedInDeck: true };
}

/// <summary>The owner's hero took damage during the current turn, including damage absorbed by Armor.</summary>
public sealed class HeroDamagedThisTurnCondition : Condition
{
    public override bool IsMet(EffectContext context) => context.Controller.HeroDamagedThisTurn;
}

/// <summary>At least one minion on either side died during the current turn.</summary>
public sealed class MinionDiedThisTurnCondition : Condition
{
    public override bool IsMet(EffectContext context) => context.Game.MinionsDiedThisTurn > 0;
}

/// <summary>A played card belongs to another non-neutral class than the controller's current hero.</summary>
public sealed class EventOtherClassCondition : Condition
{
    public override bool IsMet(EffectContext context) => context.EventSubject is Entities.Card card
        && card.Definition.Class != CardClass.Neutral && card.Definition.Class != context.Controller.Hero.Definition.Class;
}

public sealed class CanCopyFriendlyMinionCondition : Condition
{
    public override bool IsMet(EffectContext context) =>
        !context.Controller.IsBoardFull && context.EventSubject is Minion { IsMortallyWounded: false } minion
        && context.Controller.Board.Contains(minion);
}

public sealed class HealthRestoredCondition : Condition
{
    public required int Minimum { get; init; }

    public override bool IsMet(EffectContext context) => context.Controller.HealthRestoredThisGame >= Minimum;
}

public sealed class HeroPowerDamageCondition : Condition
{
    public required int Minimum { get; init; }

    public override bool IsMet(EffectContext context) => context.Controller.HeroPowerDamageThisGame >= Minimum;
}
