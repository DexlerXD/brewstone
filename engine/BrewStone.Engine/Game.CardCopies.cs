using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine;

public sealed partial class Game
{
    /// <summary>Copies mutable card properties, without copying identity, ownership or starting-deck provenance.</summary>
    /// <param name="copyEnchantments">Whether to copy enchantments (depends on V18 rules and copy direction).</param>
    private static void CopyCardProperties(Card original, Card copy, bool copyEnchantments = true)
    {
        copy.CostChange = original.CostChange;
        copy.BuffAttack = original.BuffAttack;
        copy.BuffHealth = original.BuffHealth;
        copy.ExtraKeywords = original.ExtraKeywords;
        copy.Progress = original.Progress;
        copy.MimicsEnemyHand = original.MimicsEnemyHand;
        copy.ReflectsPlays = original.ReflectsPlays;
        copy.ExpiresAtTurnEnd = original.ExpiresAtTurnEnd;
        copy.ShiftsInto = original.ShiftsInto;
        if (copyEnchantments)
            copy.Enchantments.AddRange(original.Enchantments.Select(e => e.Copy()));
        copy.ExtraDeathrattles.AddRange(original.ExtraDeathrattles);
        foreach (var (key, value) in original.Counts)
            copy.Counts[key] = value;
    }

    /// <summary>Adds a copy of a card, keeping individual enchantments and discounts. This is creation, not a draw.</summary>
    public Card? CopyCardToHand(Player player, Card original)
    {
        var copy = Register(new Card(NextId(), original.Definition, player) { CreatedBy = CurrentEffectCardId() });
        if (player.IsHandFull)
        {
            Raise(new CardBurned(player.Index, copy.Id, copy.Definition.Id));
            return null;
        }
        // V18: determine if this is "backward" copying (from play/hand to earlier zones) which loses enchantments in 12.0+
        var copyEnchantments = !Rules.TransformedCardsLoseEnchantments || !IsCopyingBackward(original, copy);
        CopyCardProperties(original, copy, copyEnchantments);
        player.Hand.Add(copy);
        Raise(new CardAddedToHand(player.Index, copy.Id, copy.Definition.Id));
        return copy;
    }

    /// <summary>
    /// Determines if copying from original to copy is "backward" (from later zone to earlier zone).
    /// V18: backward copies (play→hand, play→deck, hand→deck) don't preserve enchantments in patch 12.0+.
    /// </summary>
    private bool IsCopyingBackward(Card original, Card copy)
    {
        // Zone order: Deck (0) → Hand (1) → Play (2) → Graveyard (3)
        var fromZone = GetCardZone(original);
        var toZone = GetCardZone(copy);
        return toZone < fromZone;
    }

    private int GetCardZone(Card card)
    {
        if (card.Owner.Deck.Contains(card)) return 0;
        if (card.Owner.Hand.Contains(card)) return 1;
        if (card.Owner.Board.Any(m => m.Id == card.Id)) return 2;
        return 3; // Graveyard or not yet placed
    }

    /// <summary>Summons a copy of a card with fixed stats before summon triggers, without removing the original.</summary>
    public Minion? SummonCardCopy(Player player, Card original, int attack, int health)
    {
        if (player.IsBoardFull || original.Definition.Type != CardType.Minion)
            return null;
        var copy = Register(new Card(NextId(), original.Definition, player) { CreatedBy = CurrentEffectCardId() });
        // V18: copying from hand/deck to play is forward, so enchantments are kept in all patches
        CopyCardProperties(original, copy, copyEnchantments: true);
        copy.BuffAttack = attack - copy.Definition.Attack;
        copy.BuffHealth = health - copy.Definition.Health;
        // Fixed stats replace earlier stat enchantments while preserving keywords/deathrattles.
        foreach (var enchantment in copy.Enchantments)
            (enchantment.Attack, enchantment.Health, enchantment.SetAttack, enchantment.SetHealth) = (0, 0, null, null);
        copy.Enchantments.RemoveAll(e => e.IsEmpty);
        if (CurrentEffectCardId() is { } source)
            copy.Enchantments.Add(new Enchantment { SourceCardId = source, SetAttack = attack, SetHealth = health });
        return SummonFromCard(copy, player.Board.Count);
    }
}
