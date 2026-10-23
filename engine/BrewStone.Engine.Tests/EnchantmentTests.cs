using BrewStone.Engine.Cards;
using BrewStone.Engine.Hosting;

namespace BrewStone.Engine.Tests;

/// <summary>Buffs and auras remember the card they came from, so the client can show them.</summary>
public class EnchantmentTests
{
    private static MinionView ViewOf(Game game, int id) =>
        GameView.Build(game, 0, revealAll: true).Players.SelectMany(p => p.Board).Single(m => m.Id == id);

    [Fact]
    public void Buffs_AreShownWithTheirCard()
    {
        var game = TestGame.Start();
        var turtle = game.PutOnBoard(game.P1(), TestCards.Turtle);
        game.Play(TestCards.Blessing, turtle).AssertOk();
        game.Play(TestCards.Blessing, turtle).AssertOk();
        game.Play(TestCards.Taskmaster, turtle).AssertOk();

        var enchantments = ViewOf(game, turtle.Id).Enchantments;
        var blessing = Assert.Single(enchantments, e => e.Source.Id == TestCards.Blessing.Id);
        Assert.Equal((8, 8), (blessing.Attack, blessing.Health));
        var taskmaster = Assert.Single(enchantments, e => e.Source.Id == TestCards.Taskmaster.Id);
        Assert.True(taskmaster.ThisTurn);

        // "This turn" ones wear off; Silence removes the rest.
        game.EndTurn().AssertOk();
        Assert.DoesNotContain(ViewOf(game, turtle.Id).Enchantments, e => e.ThisTurn);
        game.Silence(turtle);
        Assert.Empty(ViewOf(game, turtle.Id).Enchantments);
    }

    [Fact]
    public void SelfBuffsAndAuras_AreShown()
    {
        var game = TestGame.Start();
        var eater = game.PutOnBoard(game.P1(), TestCards.SpellEater);
        game.PutOnBoard(game.P1(), TestCards.Captain);
        game.PutOnBoard(game.P1(), TestCards.Captain);
        game.Play(TestCards.Insight).AssertOk();

        var enchantments = ViewOf(game, eater.Id).Enchantments;
        Assert.Contains(enchantments, e => e.Source.Id == TestCards.SpellEater.Id && e.Attack == 1 && !e.FromAura);
        var aura = Assert.Single(enchantments, e => e.FromAura);
        Assert.Equal((TestCards.Captain.Id, 2, 2), (aura.Source.Id, aura.Attack, aura.Count));
    }

    [Fact]
    public void BuffsInHand_StayOnTheMinion()
    {
        var game = TestGame.Start(cards: TestCards.With("""
            { "id": "T_OUTFITTER", "name": "Outfitter", "type": "minion", "cost": 2, "attack": 1, "health": 1,
              "battlecry": [ { "do": "buffHand", "attack": 1, "health": 1 } ] }
            """));
        var card = game.Give(game.P1(), TestCards.Brute);
        game.Play(game.Cards.Get("T_OUTFITTER")).AssertOk();

        var inHand = GameView.Build(game, 0, false).Me.Hand.Single(c => c.Id == card.Id);
        Assert.Equal("T_OUTFITTER", Assert.Single(inHand.Enchantments).Source.Id);

        game.P1().SetMana(10);
        game.PlayCard(card.Id, null, null).AssertOk();
        Assert.Equal("T_OUTFITTER", Assert.Single(ViewOf(game, card.Id).Enchantments).Source.Id);
    }
}
