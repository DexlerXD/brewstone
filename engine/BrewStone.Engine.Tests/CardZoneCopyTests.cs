using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Tests;

public sealed class CardZoneCopyTests
{
    private static Game Start(string patch) => TestGame.Start(format: new GameFormat
    {
        Id = "test-card-zones", Name = "Card zone tests", Patch = patch,
    });

    [Theory]
    [InlineData("11.1.1.24589", true, false)]
    [InlineData("11.1.1.24589", false, false)]
    [InlineData("12.0.0.25770", true, true)]
    [InlineData("12.0.0.25770", false, true)]
    [InlineData("12.2.0.27358", false, true)]
    public void Copy_effect_preserves_enchantments_for_hand_and_deck_sources_from_patch_12(string patch, bool fromHand, bool keepsBuffs)
    {
        var game = Start(patch);
        var enemy = game.P2();
        enemy.Hand.Clear();
        enemy.Deck.Clear();
        var original = fromHand ? game.Give(enemy, TestCards.Brute) : game.ShuffleCardIntoDeck(enemy, TestCards.Brute);
        game.BuffInHand(original, 2, 3);
        game.ChangeCost(original, -1);
        original.ExtraKeywords = Keyword.Taunt;
        original.StartedInDeck = true;
        original.Enchantments.Add(new Enchantment { SourceCardId = "T_SOURCE", Attack = 2, Health = 3 });
        var spell = TestCards.Coin with { OnPlay = new[] { new CopyCardsEffect { FromHand = fromHand } } };

        game.Play(spell).AssertOk();

        var copy = game.P1().Hand.Last();
        Assert.NotEqual(original.Id, copy.Id);
        Assert.Same(original.Definition, copy.Definition);
        Assert.Contains(original, fromHand ? enemy.Hand : enemy.Deck);
        Assert.False(copy.StartedInDeck);
        Assert.Equal(keepsBuffs ? 2 : 0, copy.BuffAttack);
        Assert.Equal(keepsBuffs ? 3 : 0, copy.BuffHealth);
        Assert.Equal(keepsBuffs ? -1 : 0, copy.CostChange);
        Assert.Equal(keepsBuffs ? Keyword.Taunt : Keyword.None, copy.ExtraKeywords);
        if (keepsBuffs)
            Assert.NotSame(original.Enchantments[0], Assert.Single(copy.Enchantments));
        else
            Assert.Empty(copy.Enchantments);
    }

    [Fact]
    public void A_card_copied_back_to_hand_does_not_retain_played_card_properties()
    {
        var game = Start("12.0.0.25770");
        var player = game.P1();
        player.SetMana(10);
        var original = game.Give(player, TestCards.Brute);
        game.BuffInHand(original, 3, 2);
        game.ChangeCost(original, -1);
        original.ExtraKeywords = Keyword.Taunt;
        game.GiveDeathrattle(original, new[] { new DrawEffect() });
        game.PlayCard(original.Id).AssertOk();

        var copy = game.CopyCardToHand(player, original)!;

        Assert.Same(original.Definition, copy.Definition);
        Assert.Equal(original.Id, Assert.Single(player.Board).Id);
        Assert.Equal(0, copy.BuffAttack);
        Assert.Equal(0, copy.BuffHealth);
        Assert.Equal(0, copy.CostChange);
        Assert.Equal(Keyword.None, copy.ExtraKeywords);
        Assert.Empty(copy.ExtraDeathrattles);
    }

    [Theory]
    [InlineData("11.1.1.24589", false)]
    [InlineData("12.0.0.25770", true)]
    public void Summoning_a_deck_copy_retains_buffs_from_patch_12(string patch, bool keepsBuffs)
    {
        var game = Start(patch);
        var player = game.P1();
        player.Deck.Clear();
        var original = game.ShuffleCardIntoDeck(player, TestCards.Brute);
        game.BuffInHand(original, 2, 3);
        original.ExtraKeywords = Keyword.Taunt;
        var spell = TestCards.Coin with { OnPlay = new[] { new SummonFromDeckCopyEffect() } };

        game.Play(spell).AssertOk();

        var summoned = Assert.Single(player.Board);
        Assert.Same(original, Assert.Single(player.Deck));
        Assert.Equal(original.Definition.Attack + (keepsBuffs ? 2 : 0), summoned.Attack);
        Assert.Equal(original.Definition.Health + (keepsBuffs ? 3 : 0), summoned.Health);
        Assert.Equal(keepsBuffs, summoned.HasTaunt);
    }

    [Theory]
    [InlineData("11.1.1.24589", true)]
    [InlineData("12.0.0.25770", false)]
    public void Periodic_hand_transform_obeys_patch_rules_and_keeps_shifting(string patch, bool keepsBuffs)
    {
        var game = Start(patch);
        var player = game.P1();
        var filter = new Filter { Type = CardType.Minion };
        var original = game.Give(player, TestCards.Brute with { ShiftsInHand = filter });
        var index = player.Hand.IndexOf(original);
        game.BuffInHand(original, 2, 3);
        game.ChangeCost(original, -1);

        game.EndTurn().AssertOk();
        game.EndTurn().AssertOk();

        var shifted = player.Hand[index];
        Assert.NotEqual(original.Id, shifted.Id);
        Assert.Same(filter, shifted.ShiftsInto);
        Assert.Equal(keepsBuffs ? 2 : 0, shifted.BuffAttack);
        Assert.Equal(keepsBuffs ? 3 : 0, shifted.BuffHealth);
        Assert.Equal(keepsBuffs ? -1 : 0, shifted.CostChange);

        game.EndTurn().AssertOk();
        game.EndTurn().AssertOk();
        Assert.NotEqual(shifted.Id, player.Hand[index].Id);
    }
}
