using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine;

/// <summary>
/// Magnetic mechanic from Boomsday Project: Mech minions with Magnetic can be fused
/// to a friendly Mech to the left, transferring stats, keywords, enchantments and deathrattles.
/// </summary>
public sealed partial class Game
{
    /// <summary>
    /// Checks if a Magnetic minion can be magnetized to any friendly Mech on board.
    /// Returns the valid target position (to the left of a Mech) or null if no valid target exists.
    /// </summary>
    public int? GetMagneticTarget(Player player, Card magneticCard)
    {
        var target = GetMagneticTargets(magneticCard).LastOrDefault();
        return target is not null && player == magneticCard.Owner ? player.Board.IndexOf(target) : null;
    }

    private bool CanMagnetize(Card card) =>
        card.Definition.Type == CardType.Minion && GetCardKeywords(card).HasFlag(Keyword.Magnetic);

    private static bool IsMagneticTarget(Minion minion) =>
        minion.Definition.Race is Race.Mechanical or Race.All && !minion.IsDormant && !minion.IsMortallyWounded;

    internal IEnumerable<Minion> GetMagneticTargets(Card card) =>
        CanMagnetize(card) ? card.Owner.Board.Where(IsMagneticTarget) : Enumerable.Empty<Minion>();

    /// <summary>
    /// Magnetizes a minion card to a friendly Mech, transferring all stats, keywords,
    /// enchantments and deathrattles to the target. The magnetic minion is not summoned separately.
    /// </summary>
    public void Magnetize(Card magneticCard, Minion targetMech)
    {
        var player = magneticCard.Owner;

        // Transfer base stats
        targetMech.BuffAttack += magneticCard.Definition.Attack + magneticCard.BuffAttack;
        targetMech.BuffHealth += magneticCard.Definition.Health + magneticCard.BuffHealth;

        // Transfer keywords
        var keywords = GetCardKeywords(magneticCard);
        GiveKeywords(targetMech, keywords);

        // Transfer enchantments
        foreach (var enchantment in magneticCard.Enchantments)
        {
            targetMech.Enchantments.Add(enchantment.Copy());
        }

        // Transfer deathrattles from the Magnetic card
        if (magneticCard.Definition.Deathrattle.Count > 0)
        {
            targetMech.ExtraDeathrattles.Add((magneticCard.Definition.Deathrattle, NextOrder()));
        }
        foreach (var deathrattle in magneticCard.ExtraDeathrattles)
            targetMech.ExtraDeathrattles.Add((deathrattle, NextOrder()));

        Raise(new MinionMagnetized(player.Index, magneticCard.Id, targetMech.Id, magneticCard.Definition.Id));
    }
}
