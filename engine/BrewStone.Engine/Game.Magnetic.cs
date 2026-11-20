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
        if (!magneticCard.Definition.Keywords.HasFlag(Keyword.Magnetic))
            return null;

        if (magneticCard.Definition.Race != Race.Mechanical)
            return null;

        // Magnetic can only target Mechs, and must be played to the left of them
        for (int i = player.Board.Count - 1; i >= 0; i--)
        {
            var minion = player.Board[i];
            if (minion.Definition.Race == Race.Mechanical || minion.Definition.Race == Race.All)
                return i; // Position to the left of this Mech
        }

        return null;
    }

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

        Raise(new MinionMagnetized(player.Index, magneticCard.Id, targetMech.Id, magneticCard.Definition.Id));
    }
}
