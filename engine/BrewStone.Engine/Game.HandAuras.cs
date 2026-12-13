using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;

namespace BrewStone.Engine;

public sealed partial class Game
{
    internal IEnumerable<Minion> EchoAuraSources(Player player) => player.Board.Where(m =>
        !m.IsSilenced && !m.IsDormant && !m.IsMortallyWounded
        && m.Definition.PlayerAuras.Contains(PlayerFlag.HandMinionsHaveEcho));

    /// <summary>Keywords in the current zone; hand auras do not grant a keyword to a minion in play.</summary>
    public Keyword GetCardKeywords(Card card) => card.Definition.Keywords | card.ExtraKeywords | card.TemporaryWeaponKeywords
        | (card.Definition.Type == CardType.Minion && card.Owner.Hand.Contains(card) && EchoAuraSources(card.Owner).Any()
            ? Keyword.Echo : Keyword.None);

    internal IEnumerable<Enchantment> HandAuraEnchantments(Card card) =>
        card.Definition.Type == CardType.Minion && card.Owner.Hand.Contains(card)
            ? EchoAuraSources(card.Owner).Select(m => new Enchantment
                { SourceCardId = m.Definition.Id, Keywords = Keyword.Echo, FromAura = true })
            : Enumerable.Empty<Enchantment>();
}
