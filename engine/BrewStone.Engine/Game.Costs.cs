using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Entities;

namespace BrewStone.Engine;

/// <summary>
/// Card costs. The printed cost is changed by the card's own modifiers (giants,
/// "costs (0) if...") and by cost auras of minions in play (Summoning Portal).
/// </summary>
public sealed partial class Game
{
    /// <summary>What the card costs right now for its owner.</summary>
    public int GetCost(Card card) => Math.Max(0, CostBeforeFloor(card));

    private int CostBeforeFloor(Card card)
    {
        var definition = card.Definition;
        var owner = card.Owner;
        var cost = definition.Cost;
        int? setTo = null;

        if (definition.CostModifiers.Count > 0)
        {
            var context = new EffectContext(this, owner, card, Target: null);
            foreach (var modifier in definition.CostModifiers)
            {
                if (modifier.If is { } condition && !condition.IsMet(context))
                    continue;

                if (modifier.SetTo is { } value)
                    setTo = value;
                else
                    cost += modifier.Amount * Count(modifier.Per, modifier.Where, owner, card);
            }
        }

        foreach (var minion in AllMinions.Where(m => !m.IsSilenced).OrderBy(m => m.Order))
        {
            foreach (var aura in minion.Definition.CostAuras)
            {
                if (!AffectsPlayer(aura.Player, minion.Controller, owner)
                    || (aura.Where is { } filter && !filter.Matches(card)))
                    continue;
                if (aura.FirstEachTurn
                    && (owner != CurrentPlayer || owner.CardsPlayedThisTurn.Any(c => aura.Where is null || aura.Where.Matches(c))))
                    continue;

                if (aura.SetTo is { } fixedCost)
                {
                    setTo = fixedCost;
                    continue;
                }

                cost = aura.Amount < 0
                    ? Math.Max(Math.Min(cost, aura.Minimum), cost + aura.Amount)
                    : cost + aura.Amount;
            }
        }

        foreach (var effect in ActiveCostEffects(card))
        {
            if (effect.SetTo is { } value)
                setTo = value;
            else
                cost += effect.Amount;
        }

        return setTo ?? cost + card.CostChange;
    }

    /// <summary>Sets an individual current cost without losing reductions hidden by the zero floor.</summary>
    internal void SetCurrentCardCost(Card card, int cost) => ChangeCost(card, cost - CostBeforeFloor(card));

    private IEnumerable<CostEffect> ActiveCostEffects(Card card) =>
        card.Owner.CostEffects.Where(e => (e.Turn is null || e.Turn >= Turn) && e.FromTurn <= Turn
                                          && (e.Uses is null || e.Uses > 0)
                                          && (e.Where is null || e.Where.Matches(card.Definition)));

    /// <summary>Uses up "next card" cost effects that applied to a card being played.</summary>
    private void ConsumeCostEffects(Card card)
    {
        foreach (var effect in ActiveCostEffects(card).ToList())
        {
            if (effect.Uses is { } uses)
                effect.Uses = uses - 1;
        }

        card.Owner.CostEffects.RemoveAll(e => e.Uses <= 0 || (e.Turn is { } turn && turn < Turn));
    }

    /// <summary>
    /// Counts things for "per" (cost modifiers, buffs, heals) from the owner's point of view.
    /// <paramref name="self"/> is the card or minion asking, which "other" counters leave out.
    /// </summary>
    internal int Count(CostCounter counter, Filter? where, Player owner, Entity? self) => counter switch
    {
        CostCounter.None => 1,
        CostCounter.OtherCardsInHand => owner.Hand.Count(c => c != self),
        CostCounter.EnemyCardsInHand => owner.Opponent.Hand.Count,
        CostCounter.Minions => AllMinions.Count(m => m != self && (where is null || where.Matches(m))),
        CostCounter.HeroDamage => owner.Hero.Damage,
        CostCounter.ManaSpentOnSpells => owner.ManaSpentOnSpells,
        CostCounter.SpellsCastThisGame => where is null ? owner.SpellsCastThisGame : owner.SpellsCast.Count(where.Matches),
        CostCounter.SecretsPlayedThisGame => owner.SecretsPlayedThisGame,
        CostCounter.SelfAttack => (self as Character)?.Attack ?? 0,
        CostCounter.CardsPlayedThisTurn => owner.CardsPlayedThisTurn.Count,
        CostCounter.SummonedThisGame => owner.MinionsSummonedThisGame.Count(c => where is null || where.Matches(c)),
        CostCounter.OverloadedThisGame => owner.OverloadedThisGame,
        CostCounter.OtherClassCardsPlayed => owner.CardsPlayedThisGame.Count(c =>
            c.Class != CardClass.Neutral && c.Class != owner.Hero.Definition.Class),
        CostCounter.WeaponAttack => owner.Weapon?.Attack ?? 0,
        CostCounter.WeaponDurability => owner.Weapon?.Durability ?? 0,
        CostCounter.EnemyMinions => owner.Opponent.Board.Count(m => where is null || where.Matches(m)),
        CostCounter.FriendlyMinions => owner.Board.Count(m => where is null || where.Matches(m)),
        CostCounter.OtherFriendlyMinions => owner.Board.Count(m => m != self && (where is null || where.Matches(m))),
        CostCounter.DiscardedThisGame => owner.Discarded.Count(c => where is null || where.Matches(c)),
        CostCounter.PlayedLastTurn => owner.CardsPlayedLastTurn.Count(c => where is null || where.Matches(c)),
        CostCounter.MinionsDiedThisTurn => MinionsDiedThisTurn,
        CostCounter.Armor => owner.Hero.Armor,
        CostCounter.FriendlyDeaths => owner.Graveyard.Count(c => where is null || where.Matches(c)),
        _ => 0,
    };

    private static bool AffectsPlayer(PlayerSelector selector, Player auraOwner, Player cardOwner) => selector switch
    {
        PlayerSelector.Friendly => cardOwner == auraOwner,
        PlayerSelector.Enemy => cardOwner != auraOwner,
        _ => true,
    };
}
