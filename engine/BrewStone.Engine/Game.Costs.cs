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
    public int GetCost(Card card)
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

        foreach (var minion in AllMinions.Where(m => !m.IsSilenced).OrderBy(m => m.PlayOrder))
        {
            foreach (var aura in minion.Definition.CostAuras)
            {
                if (!AffectsPlayer(aura.Player, minion.Controller, owner)
                    || (aura.Where is { } filter && !filter.Matches(definition)))
                    continue;

                cost = aura.Amount < 0
                    ? Math.Max(Math.Min(cost, aura.Minimum), cost + aura.Amount)
                    : cost + aura.Amount;
            }
        }

        return Math.Max(0, setTo ?? cost + card.CostChange);
    }

    /// <summary>
    /// Counts things for "per" (cost modifiers, buffs, heals) from the owner's point of view.
    /// <paramref name="self"/> is the card or minion asking, which "other" counters leave out.
    /// </summary>
    internal int Count(CostCounter counter, Filter? where, Player owner, Entity? self) => counter switch
    {
        CostCounter.None => 1,
        CostCounter.OtherCardsInHand => owner.Hand.Count(c => c != self),
        CostCounter.Minions => AllMinions.Count(m => m != self),
        CostCounter.HeroDamage => owner.Hero.Damage,
        CostCounter.SpellsCastThisGame => owner.SpellsCastThisGame,
        CostCounter.WeaponAttack => owner.Weapon?.Attack ?? 0,
        CostCounter.WeaponDurability => owner.Weapon?.Durability ?? 0,
        CostCounter.EnemyMinions => owner.Opponent.Board.Count(m => where is null || where.Matches(m)),
        CostCounter.FriendlyMinions => owner.Board.Count(m => where is null || where.Matches(m)),
        CostCounter.OtherFriendlyMinions => owner.Board.Count(m => m != self && (where is null || where.Matches(m))),
        _ => 0,
    };

    private static bool AffectsPlayer(PlayerSelector selector, Player auraOwner, Player cardOwner) => selector switch
    {
        PlayerSelector.Friendly => cardOwner == auraOwner,
        PlayerSelector.Enemy => cardOwner != auraOwner,
        _ => true,
    };
}
