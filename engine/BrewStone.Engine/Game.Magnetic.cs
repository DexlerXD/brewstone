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

        var upgrade = new MagneticUpgrade(magneticCard.Definition,
            magneticCard.Definition.Attack + magneticCard.BuffAttack,
            magneticCard.Definition.Health + magneticCard.BuffHealth,
            GetCardKeywords(magneticCard),
            magneticCard.Enchantments.Select(e => e.Copy()).ToArray(),
            magneticCard.ExtraDeathrattles.ToArray());
        ApplyMagneticUpgrade(targetMech, upgrade);
        Raise(new KeywordsGained(targetMech.Id, upgrade.Keywords.ToString()));

        Raise(new MinionMagnetized(player.Index, magneticCard.Id, targetMech.Id, magneticCard.Definition.Id));
    }

    private void ApplyMagneticUpgrade(Minion target, MagneticUpgrade upgrade)
    {
        target.BuffAttack += upgrade.Attack;
        target.BuffHealth += upgrade.Health;
        target.Keywords |= upgrade.Keywords;
        target.Enchantments.AddRange(upgrade.Enchantments.Select(e => e.Copy()));
        if (upgrade.Definition.Deathrattle.Count > 0)
            target.ExtraDeathrattles.Add((upgrade.Definition.Deathrattle, NextOrder()));
        foreach (var deathrattle in upgrade.ExtraDeathrattles)
            target.ExtraDeathrattles.Add((deathrattle, NextOrder()));
        target.MagneticUpgrades.Add(upgrade.Copy());
    }

    /// <summary>Restores only Magnetic upgrades, before summon triggers inspect the new minion.</summary>
    internal Minion? ResurrectMech(Player player, MechDeath death)
    {
        if (player.IsBoardFull) return null;
        var card = Register(new Card(NextId(), death.Definition, player) { CreatedBy = CurrentEffectCardId() });
        return SummonFromCard(card, player.Board.Count, magneticUpgrades: death.Upgrades);
    }

}
