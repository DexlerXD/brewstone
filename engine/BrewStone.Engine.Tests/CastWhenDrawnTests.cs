using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

public sealed class CastWhenDrawnTests
{
    private static readonly CardDefinition Trap = TestCards.Coin with
    {
        Id = "T_DRAW_TRAP", Name = "Draw Trap", CastWhenDrawn = true,
        OnPlay = new[] { new GainArmorEffect { Amount = 3 } },
    };

    private static Game Start(string formatId, params CardDefinition[] next) => TestGame.Start(
        firstDeck: TestGame.Motes(4).Concat(next), format: GameFormat.Get(formatId));

    [Theory]
    [InlineData("standard-boomsday-release", false)]
    [InlineData("standard-boomsday-final", true)]
    public void A_draw_cast_resolves_before_replacement_and_leaves_the_next_card_alone(string formatId, bool replaces)
    {
        var game = Start(formatId, Trap, TestCards.Brute, TestCards.Mote);
        var player = game.P1();
        var original = player.Deck[0];
        var before = game.Log.Count;

        Assert.Same(original, game.DrawCard(player));

        var events = game.Log.Skip(before).ToList();
        Assert.Equal(3, player.Hero.Armor);
        Assert.DoesNotContain(original, player.Hand);
        Assert.Equal(Trap.Id, Assert.Single(events.OfType<CardCastWhenDrawn>()).CardDefinitionId);
        Assert.Equal(replaces ? 2 : 1, events.OfType<CardDrawn>().Count());
        if (replaces)
        {
            Assert.True(events.FindIndex(e => e is CardCastWhenDrawn) < events.FindLastIndex(e => e is CardDrawn));
            Assert.Same(TestCards.Brute, player.Hand.Last().Definition);
        }
        Assert.Equal(replaces ? 1 : 2, player.Deck.Count);
    }

    [Fact]
    public void Chained_draw_casts_each_resolve_then_empty_deck_applies_fatigue_once()
    {
        var game = Start("standard-boomsday-final", Trap, Trap);
        var player = game.P1();
        var before = game.Log.Count;
        var original = player.Deck[0];

        Assert.Same(original, game.DrawCard(player));

        var events = game.Log.Skip(before).ToList();
        Assert.Equal(2, events.OfType<CardDrawn>().Count());
        Assert.Equal(2, events.OfType<CardCastWhenDrawn>().Count());
        Assert.Equal(1, Assert.Single(events.OfType<FatigueDamage>()).Amount);
        Assert.Equal(5, player.Hero.Armor);
    }

    [Fact]
    public void A_filtered_draw_cast_replaces_from_the_top_of_the_deck()
    {
        var game = Start("standard-boomsday-final", TestCards.Brute, Trap, TestCards.Mote);
        var player = game.P1();
        var original = player.Deck[1];

        Assert.Same(original, game.DrawMatching(player, new Filter { Type = CardType.Spell }));

        Assert.Equal(3, player.Hero.Armor);
        Assert.Same(TestCards.Brute, player.Hand.Last().Definition);
        Assert.Same(TestCards.Mote, Assert.Single(player.Deck).Definition);
    }

    [Fact]
    public void A_full_hand_burns_the_draw_without_casting_or_replacement()
    {
        var game = Start("standard-boomsday-final", Trap, TestCards.Brute);
        var player = game.P1();
        while (!player.IsHandFull)
            game.Give(player, TestCards.Mote);
        var before = game.Log.Count;

        Assert.Null(game.DrawCard(player));

        Assert.Equal(Trap.Id, Assert.Single(game.Log.Skip(before).OfType<CardBurned>()).CardDefinitionId);
        Assert.DoesNotContain(game.Log.Skip(before), e => e is CardCastWhenDrawn);
        Assert.Same(TestCards.Brute, Assert.Single(player.Deck).Definition);
    }

    [Theory]
    [InlineData("LOOT_026e")]
    [InlineData("LOOT_106t")]
    [InlineData("LOOT_526t")]
    public void Versioned_effects_leave_the_replacement_draw_to_the_engine_in_12_2(string id)
    {
        var release = CardDatabase.ForFormat(GameFormat.Get("standard-boomsday-release")).Get(id);
        var final = CardDatabase.ForFormat(GameFormat.Get("standard-boomsday-final")).Get(id);

        Assert.True(release.CastWhenDrawn);
        Assert.True(final.CastWhenDrawn);
        Assert.Single(release.OnPlay.OfType<DrawEffect>());
        Assert.Empty(final.OnPlay.OfType<DrawEffect>());
    }
}
