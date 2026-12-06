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
    [InlineData("12.2.0.27358", true, true)]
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
    [InlineData("12.2.0.27358", true)]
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
    [InlineData("12.2.0.27358", false)]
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

    [Theory]
    [InlineData("11.1.1.24589", true)]
    [InlineData("12.0.0.25770", false)]
    [InlineData("12.2.0.27358", false)]
    public void Deck_transform_drops_enchantments_from_patch_12_without_revealing_the_card(string patch, bool keepsBuffs)
    {
        var game = Start(patch);
        var player = game.P1();
        player.Deck.Clear();
        var original = game.ShuffleCardIntoDeck(player, TestCards.Brute);
        original.StartedInDeck = true;
        game.BuffInHand(original, 2, 3);
        game.ChangeCost(original, -1);
        original.ExtraKeywords = Keyword.Taunt;
        game.GiveDeathrattle(original, new[] { new DrawEffect() });
        original.Enchantments.Add(new Enchantment { SourceCardId = "T_SOURCE", Attack = 2, Health = 3 });
        var before = game.Log.Count;

        game.TransformInDeck(original, TestCards.Mote);

        var transformed = Assert.Single(player.Deck);
        Assert.Same(TestCards.Mote, transformed.Definition);
        Assert.True(transformed.StartedInDeck);
        Assert.Equal(keepsBuffs ? 2 : 0, transformed.BuffAttack);
        Assert.Equal(keepsBuffs ? 3 : 0, transformed.BuffHealth);
        Assert.Equal(keepsBuffs ? -1 : 0, transformed.CostChange);
        Assert.Equal(keepsBuffs ? Keyword.Taunt : Keyword.None, transformed.ExtraKeywords);
        Assert.Equal(keepsBuffs ? 1 : 0, transformed.ExtraDeathrattles.Count);
        Assert.Empty(game.Log.Skip(before));
        if (keepsBuffs)
            Assert.NotSame(original.Enchantments[0], transformed.Enchantments[0]);
        else
            Assert.Empty(transformed.Enchantments);
    }

    [Theory]
    [InlineData("11.1.1.24589", false)]
    [InlineData("12.0.0.25770", true)]
    [InlineData("12.2.0.27358", true)]
    public void Benedictus_retains_deck_enchantments_from_patch_12_but_backwards_copies_do_not(string patch, bool keepsBuffs)
    {
        var game = Start(patch);
        var player = game.P1();
        player.Hand.Clear();
        player.Deck.Clear();
        game.P2().Deck.Clear();
        var original = game.ShuffleCardIntoDeck(game.P2(), TestCards.Brute);
        original.StartedInDeck = true;
        game.BuffInHand(original, 2, 3);
        game.ChangeCost(original, -1);
        original.ExtraKeywords = Keyword.Taunt;
        game.GiveDeathrattle(original, new[] { new DrawEffect() });
        original.Enchantments.Add(new Enchantment { SourceCardId = "T_SOURCE", Attack = 2, Health = 3 });

        game.Play(TestCards.Coin with { OnPlay = CardDatabase.Default.Get("ICC_215").OnPlay }).AssertOk();

        var copy = Assert.Single(player.Deck);
        Assert.NotEqual(original.Id, copy.Id);
        Assert.Same(player, copy.Owner);
        Assert.False(copy.StartedInDeck);
        Assert.Same(original, Assert.Single(game.P2().Deck));
        Assert.Equal(keepsBuffs ? 2 : 0, copy.BuffAttack);
        Assert.Equal(keepsBuffs ? 3 : 0, copy.BuffHealth);
        Assert.Equal(keepsBuffs ? -1 : 0, copy.CostChange);
        Assert.Equal(keepsBuffs ? Keyword.Taunt : Keyword.None, copy.ExtraKeywords);
        Assert.Equal(keepsBuffs ? 1 : 0, copy.ExtraDeathrattles.Count);
        if (keepsBuffs)
            Assert.NotSame(original.Enchantments[0], copy.Enchantments[0]);
        else
            Assert.Empty(copy.Enchantments);

        game.DrawCard(player);
        player.Deck.Clear();
        game.Play(TestCards.Coin with { OnPlay = CardDatabase.Default.Get("ICC_091").OnPlay }).AssertOk();

        var backwards = Assert.Single(player.Deck);
        Assert.Equal(0, backwards.BuffAttack);
        Assert.Equal(0, backwards.BuffHealth);
        Assert.Equal(0, backwards.CostChange);
        Assert.Equal(Keyword.None, backwards.ExtraKeywords);
        Assert.Empty(backwards.ExtraDeathrattles);
        Assert.Empty(backwards.Enchantments);
        game.BuffInHand(copy, 1, 0);
        Assert.Equal(2, original.BuffAttack);
    }

    [Theory]
    [InlineData("12.0.0.25770")]
    [InlineData("12.2.0.27358")]
    public void Copy_of_a_shifted_card_keeps_buffs_but_does_not_keep_shifting(string patch)
    {
        var game = Start(patch);
        var player = game.P1();
        var original = game.Give(player, TestCards.Brute);
        original.ShiftsInto = new Filter { Type = CardType.Minion };
        game.BuffInHand(original, 2, 3);

        var copy = game.CopyCardToHand(player, original)!;

        Assert.Equal(2, copy.BuffAttack);
        Assert.Equal(3, copy.BuffHealth);
        Assert.Null(copy.ShiftsInto);
        game.EndTurn().AssertOk();
        game.EndTurn().AssertOk();
        Assert.Contains(copy, player.Hand);
        Assert.DoesNotContain(original, player.Hand);
        Assert.NotNull(player.Hand.Single(c => c.ShiftsInto is not null));
    }

    [Theory]
    [InlineData("standard-boomsday-release", 5, 5)]
    [InlineData("standard-boomsday-final", 5, 5)]
    [InlineData("standard-boomsday-release", 5, null)]
    [InlineData("standard-boomsday-final", 5, null)]
    [InlineData("standard-boomsday-release", null, 5)]
    [InlineData("standard-boomsday-final", null, 5)]
    public void Fixed_stat_deck_copies_have_their_final_size_when_summon_triggers_check_them(string formatId, int? attack, int? health)
    {
        var cards = TestCards.Database.With(("copy-watcher.json", """
        {"cards":[
          {"id":"T_COPY_WATCHER","name":"Copy watcher","type":"minion","cost":0,"attack":1,"health":2,
           "triggers":[{"on":"minionSummoned","scope":"otherFriendlyMinion","where":{"attack":5},
             "effects":[{"do":"gainArmor","amount":1}]}]}
        ]}
        """));
        var game = TestGame.Start(cards: cards, format: GameFormat.Get(formatId));
        var player = game.P1();
        game.PutOnBoard(player, cards.Get("T_COPY_WATCHER"));
        player.Deck.Clear();
        var original = game.ShuffleCardIntoDeck(player, TestCards.Brute);
        game.BuffInHand(original, 3, 2);
        original.Enchantments.Add(new Enchantment { SourceCardId = "T_BUFF", Attack = 3, Health = 2 });
        original.ExtraKeywords = Keyword.Taunt;
        game.GiveDeathrattle(original, new[] { new DrawEffect() });

        game.Play(TestCards.Coin with
        {
            OnPlay = new[] { new SummonFromDeckCopyEffect { Attack = attack, Health = health } },
        }).AssertOk();

        var copy = player.Board.Last();
        Assert.Equal(attack ?? 7, copy.Attack);
        Assert.Equal(health ?? 7, copy.Health);
        Assert.True(copy.HasTaunt);
        Assert.Single(copy.ExtraDeathrattles);
        Assert.Equal(attack == 5 ? 1 : 0, player.Hero.Armor);
        Assert.Same(original, Assert.Single(player.Deck));
        Assert.Equal(3, original.BuffAttack);
        Assert.Equal(2, original.BuffHealth);
        Assert.Equal(3, original.Enchantments[0].Attack);
        Assert.Equal(2, original.Enchantments[0].Health);
    }
}
