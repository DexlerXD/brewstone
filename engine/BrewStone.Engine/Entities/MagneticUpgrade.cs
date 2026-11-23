using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;

namespace BrewStone.Engine.Entities;

/// <summary>The attachment as it was magnetized, independent of later changes to either card.</summary>
internal sealed record MagneticUpgrade(
    CardDefinition Definition, int Attack, int Health, Keyword Keywords,
    IReadOnlyList<Enchantment> Enchantments, IReadOnlyList<IReadOnlyList<EffectSpec>> ExtraDeathrattles)
{
    internal MagneticUpgrade Copy() => this with { Enchantments = Enchantments.Select(e => e.Copy()).ToArray() };
}

/// <summary>A death, rather than a distinct card name: repeat deaths remain separate resurrection candidates.</summary>
internal sealed record MechDeath(CardDefinition Definition, IReadOnlyList<MagneticUpgrade> Upgrades);
