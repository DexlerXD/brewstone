using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine;

public sealed partial class Game
{
    /// <summary>Copies mutable card properties, without copying identity, ownership or starting-deck provenance.</summary>
    private static void CopyCardProperties(Card original, Card copy)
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
        copy.Enchantments.AddRange(original.Enchantments.Select(e => e.Copy()));
        copy.ExtraDeathrattles.AddRange(original.ExtraDeathrattles);
        foreach (var (key, value) in original.Counts)
            copy.Counts[key] = value;
    }

    /// <summary>Adds a copy to hand, with enchantments if the format and source zone allow it.</summary>
    public Card? CopyCardToHand(Player player, Card original)
    {
        var copy = Register(new Card(NextId(), original.Definition, player) { CreatedBy = CurrentEffectCardId() });
        if (player.IsHandFull)
        {
            Raise(new CardBurned(player.Index, copy.Id, copy.Definition.Id));
            return null;
        }
        // The destination is hand. From patch 12.0, only a source in hand or deck retains its properties.
        if (!Rules.CopiesRetainEnchantmentsByZone || original.Owner.Hand.Contains(original) || original.Owner.Deck.Contains(original))
            CopyCardProperties(original, copy);
        player.Hand.Add(copy);
        Raise(new CardAddedToHand(player.Index, copy.Id, copy.Definition.Id));
        return Rules.CopiesRetainEnchantmentsByZone ? Identify(copy) : copy;
    }

    /// <summary>Summons an enchanted copy of a card in hand or deck without moving the original.</summary>
    internal Minion? SummonCardCopy(Player player, Card original)
    {
        if (player.IsBoardFull || original.Definition.Type != CardType.Minion)
            return null;
        var copy = Register(new Card(NextId(), original.Definition, player) { CreatedBy = CurrentEffectCardId() });
        CopyCardProperties(original, copy);
        return SummonFromCard(copy, player.Board.Count);
    }

    /// <summary>Summons a copy of a card with fixed stats before summon triggers, without removing the original.</summary>
    public Minion? SummonCardCopy(Player player, Card original, int attack, int health)
    {
        if (player.IsBoardFull || original.Definition.Type != CardType.Minion)
            return null;
        var copy = Register(new Card(NextId(), original.Definition, player) { CreatedBy = CurrentEffectCardId() });
        CopyCardProperties(original, copy);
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
