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
        copy.TemporaryWeaponKeywords = original.TemporaryWeaponKeywords;
        copy.Progress = original.Progress;
        copy.MimicsEnemyHand = original.MimicsEnemyHand;
        copy.ReflectsPlays = original.ReflectsPlays;
        copy.ExpiresAtTurnEnd = original.ExpiresAtTurnEnd;
        copy.ShiftsInto = original.ShiftsInto;
        copy.CopiesLastMinionPlayed = original.CopiesLastMinionPlayed;
        copy.LastMinionCopyTemplate = original.LastMinionCopyTemplate;
        copy.DiscardAtTurnEndOf = original.DiscardAtTurnEndOf;
        copy.Enchantments.AddRange(original.Enchantments.Select(e => e.Copy()));
        copy.ExtraDeathrattles.AddRange(original.ExtraDeathrattles);
        copy.RetainedSpellDamage = original.RetainedSpellDamage;
        copy.RetainedTriggers = original.RetainedTriggers?.ToList();
        foreach (var (key, value) in original.Counts)
            copy.Counts[key] = value;
    }

    /// <summary>Adds a copy to hand, with enchantments if the format and source zone allow it.</summary>
    public Card? CopyCardToHand(Player player, Card original) =>
        CopyCardToHand(player, original, fromDiscard: false);

    internal Card? CopyCardToHand(Player player, Card original, bool fromDiscard)
    {
        var copy = Register(new Card(NextId(), original.Definition, player) { CreatedBy = CurrentEffectCardId() });
        if (player.IsHandFull)
        {
            Raise(new CardBurned(player.Index, copy.Id, copy.Definition.Id));
            return null;
        }
        // The destination is hand. From patch 12.0, only a source in hand or deck retains its properties.
        if (fromDiscard || !Rules.CopiesRetainEnchantmentsByZone || original.Owner.Hand.Contains(original) || original.Owner.Deck.Contains(original))
            CopyCardProperties(original, copy);
        // Shifter Zerus's ongoing transformation belongs to the original, not its copied form.
        if (Rules.CopiesRetainEnchantmentsByZone)
            copy.ShiftsInto = null;
        player.Hand.Add(copy);
        Raise(new CardAddedToHand(player.Index, copy.Id, copy.Definition.Id));
        return Rules.CopiesRetainEnchantmentsByZone ? Identify(copy) : copy;
    }

    /// <summary>Shuffles a copy into a deck; only deck-to-deck copies keep enchantments from patch 12.0.</summary>
    internal Card ShuffleCardCopyIntoDeck(Player player, Card original, bool triggerShuffle = true)
    {
        var copy = ShuffleCardIntoDeck(player, original.Definition, triggerShuffle);
        if (Rules.CopiesRetainEnchantmentsByZone && original.Owner.Deck.Contains(original))
            CopyCardProperties(original, copy);
        copy.ShiftsInto = null;
        return copy;
    }

    /// <summary>Summons an enchanted copy of a card in hand or deck without moving the original.</summary>
    internal Minion? SummonCardCopy(Player player, Card original) => SummonCardCopy(player, original, null, null);

    /// <summary>Summons a copy of a card with fixed stats before summon triggers, without removing the original.</summary>
    public Minion? SummonCardCopy(Player player, Card original, int? attack, int? health)
    {
        if (player.IsBoardFull || original.Definition.Type != CardType.Minion)
            return null;
        var copy = Register(new Card(NextId(), original.Definition, player) { CreatedBy = CurrentEffectCardId() });
        CopyCardProperties(original, copy);
        if (attack is { } newAttack)
            copy.BuffAttack = newAttack - copy.Definition.Attack;
        if (health is { } newHealth)
            copy.BuffHealth = newHealth - copy.Definition.Health;
        // Fixed stats replace earlier stat enchantments while preserving keywords/deathrattles.
        foreach (var enchantment in copy.Enchantments)
        {
            if (attack is not null)
                (enchantment.Attack, enchantment.SetAttack) = (0, null);
            if (health is not null)
                (enchantment.Health, enchantment.SetHealth) = (0, null);
        }
        copy.Enchantments.RemoveAll(e => e.IsEmpty);
        if ((attack is not null || health is not null) && CurrentEffectCardId() is { } source)
            copy.Enchantments.Add(new Enchantment { SourceCardId = source, SetAttack = attack, SetHealth = health });
        return SummonFromCard(copy, player.Board.Count);
    }
}
