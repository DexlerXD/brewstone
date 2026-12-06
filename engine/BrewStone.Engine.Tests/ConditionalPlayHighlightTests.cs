using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Hosting;

namespace BrewStone.Engine.Tests;

public sealed class ConditionalPlayHighlightTests
{
    private static readonly CardDatabase Cards = Load();
    private static CardDatabase Load()
    {
        using var stream = typeof(ConditionalPlayHighlightTests).Assembly.GetManifestResourceStream("BrewStone.Engine.Tests.HandHighlightData.json")!;
        var data = HearthstoneJsonConverter.Convert(new StreamReader(stream).ReadToEnd(), build: "23966");
        return TestCards.On(CardDatabase.ForFormat(GameFormat.Get("standard-witchwood-release"))
            .WithCardData(("highlight-data.json", data.Json)).Database);
    }
    private static Game Start() => TestGame.Start(cards: Cards, format: GameFormat.Get("standard-witchwood-release"));
    private static HandCardView View(Game game, int cardId) => GameView.Build(game, 0).Me.Hand.Single(c => c.Id == cardId);

    [Theory]
    [InlineData("CS2_073")]
    [InlineData("EX1_124")]
    [InlineData("EX1_133")]
    [InlineData("EX1_134")]
    public void Actual_combo_cards_light_only_after_another_play_and_reset_next_turn(string id)
    {
        var game = Start(); game.P1().SetMana(10);
        game.PutOnBoard(game.P1(), TestCards.Brute);
        var card = game.Give(game.P1(), Cards.Get(id));
        Assert.True(View(game, card.Id).Playable);
        Assert.False(View(game, card.Id).ConditionalEffectActive);
        game.Play(TestCards.Coin).AssertOk();
        Assert.True(View(game, card.Id).ConditionalEffectActive);
        game.EndTurn().AssertOk(); game.EndTurn().AssertOk();
        Assert.True(View(game, card.Id).Playable);
        Assert.False(View(game, card.Id).ConditionalEffectActive);
    }

    [Theory]
    [InlineData("GIL_130", 1)]
    [InlineData("GIL_530", 0)]
    [InlineData("GIL_837", 1)]
    [InlineData("GIL_838", 1)]
    public void Parity_battlecries_follow_the_remaining_deck_and_ignore_discounts(string id, int parity)
    {
        var game = Start(); game.P1().SetMana(10);
        game.P1().Deck.Clear();
        var matching = TestCards.Brute with { Cost = parity == 1 ? 3 : 2 };
        var mismatch = matching with { Id = "BAD_PARITY", Cost = matching.Cost + 1 };
        var inDeck = game.ShuffleCardIntoDeck(game.P1(), matching);
        var card = game.Give(game.P1(), Cards.Get(id));
        Assert.True(View(game, card.Id).ConditionalEffectActive);
        game.ChangeCost(inDeck, -1);
        Assert.True(View(game, card.Id).ConditionalEffectActive);
        var bad = game.ShuffleCardIntoDeck(game.P1(), mismatch);
        Assert.False(View(game, card.Id).ConditionalEffectActive);
        game.DrawSpecific(game.P1(), bad);
        Assert.True(View(game, card.Id).ConditionalEffectActive);
        game.P1().Deck.Clear();
        Assert.True(View(game, card.Id).ConditionalEffectActive); // Empty satisfies either parity.
    }

    [Fact]
    public void Damage_upgrade_does_not_light_for_its_normal_damage_branch()
    {
        var game = Start(); game.P1().SetMana(10);
        var strike = game.Give(game.P1(), Cards.Get("EX1_408"));
        Assert.False(View(game, strike.Id).ConditionalEffectActive);
        game.DealDamage(null, game.P1().Hero, 18);
        Assert.True(View(game, strike.Id).ConditionalEffectActive);
    }

    [Fact]
    public void Kill_Command_lights_for_a_friendly_beast_and_turns_off_when_it_leaves()
    {
        var game = Start(); game.P1().SetMana(10);
        var card = game.Give(game.P1(), Cards.Get("EX1_539"));
        Assert.False(View(game, card.Id).ConditionalEffectActive);
        game.PutOnBoard(game.P2(), TestCards.Brute with { Race = Race.Beast });
        Assert.False(View(game, card.Id).ConditionalEffectActive);
        var beast = game.PutOnBoard(game.P1(), TestCards.Brute with { Race = Race.Beast });
        Assert.True(View(game, card.Id).ConditionalEffectActive);
        game.Destroy(beast); game.Settle();
        Assert.False(View(game, card.Id).ConditionalEffectActive);
    }

    [Fact]
    public void Electrowright_follows_the_current_cost_of_spells_in_hand()
    {
        var game = BoomsdayCompletionFixture.Start("standard-boomsday-release"); game.P1().SetMana(10);
        var card = game.Give(game.P1(), game.Cards.Get("BOT_550"));
        Assert.False(View(game, card.Id).ConditionalEffectActive);
        var spell = game.Give(game.P1(), TestCards.Coin with { Cost = 5 });
        Assert.True(View(game, card.Id).ConditionalEffectActive);
        game.ChangeCost(spell, -1);
        Assert.False(View(game, card.Id).ConditionalEffectActive);
        game.ChangeCost(spell, 1);
        Assert.True(View(game, card.Id).ConditionalEffectActive);
    }

    [Theory]
    [InlineData("LOOT_537")]
    [InlineData("KAR_070")]
    public void Hand_discount_battlecries_require_an_eligible_other_card(string id)
    {
        var game = Start(); game.P1().SetMana(10);
        var card = game.Give(game.P1(), Cards.Get(id));
        Assert.False(View(game, card.Id).ConditionalEffectActive);
        game.Give(game.P1(), TestCards.Coin with { Class = CardClass.Mage });
        Assert.True(View(game, card.Id).ConditionalEffectActive);
    }

    [Fact]
    public void Corpsetaker_requires_a_minion_with_a_matching_keyword_in_the_deck()
    {
        var game = Start(); game.P1().SetMana(10); game.P1().Deck.Clear();
        var card = game.Give(game.P1(), Cards.Get("ICC_912"));
        Assert.False(View(game, card.Id).ConditionalEffectActive);
        game.ShuffleIntoDeck(game.P1(), TestCards.Coin with { Keywords = Keyword.Taunt });
        Assert.False(View(game, card.Id).ConditionalEffectActive);
        var minion = game.ShuffleCardIntoDeck(game.P1(), TestCards.Brute with { Keywords = Keyword.Lifesteal });
        Assert.True(View(game, card.Id).ConditionalEffectActive);
        game.DrawSpecific(game.P1(), minion);
        Assert.False(View(game, card.Id).ConditionalEffectActive);
    }

    [Fact]
    public void Standalone_negative_bonus_is_not_mistaken_for_a_normal_branch()
    {
        var game = Start(); game.P1().SetMana(10);
        var card = game.Give(game.P1(), Cards.Get("GIL_624"));
        Assert.True(View(game, card.Id).ConditionalEffectActive);
        var other = game.PutOnBoard(game.P1(), TestCards.Brute);
        Assert.False(View(game, card.Id).ConditionalEffectActive);
        game.Destroy(other); game.Settle();
        Assert.True(View(game, card.Id).ConditionalEffectActive);
        game.PutOnBoard(game.P2(), TestCards.Brute);
        Assert.False(View(game, card.Id).ConditionalEffectActive);
    }

    [Fact]
    public void Prince_Taldaram_conditional_target_follows_the_remaining_deck()
    {
        var game = Start(); game.P1().SetMana(10);
        game.PutOnBoard(game.P2(), TestCards.Brute);
        var card = game.Give(game.P1(), Cards.Get("ICC_852"));
        Assert.True(View(game, card.Id).ConditionalEffectActive);
        var bad = game.ShuffleCardIntoDeck(game.P1(), TestCards.Brute with { Cost = 3 });
        Assert.False(View(game, card.Id).ConditionalEffectActive);
        game.DrawSpecific(game.P1(), bad);
        Assert.True(View(game, card.Id).ConditionalEffectActive);
    }

    [Fact]
    public void Conditional_target_for_a_scripted_battlecry_uses_the_same_activation_state()
    {
        var game = Start(); game.P1().SetMana(10);
        game.PutOnBoard(game.P2(), TestCards.Brute);
        var acolyte = game.Give(game.P1(), Cards.Get("LOOT_528"));
        Assert.False(View(game, acolyte.Id).ConditionalEffectActive);
        game.Give(game.P1(), TestCards.Brute with { Race = Race.Dragon });
        Assert.True(View(game, acolyte.Id).ConditionalEffectActive);
    }
}
