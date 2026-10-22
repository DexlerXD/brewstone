using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

public class TurnTests
{
    [Fact]
    public void Start_DealsStartingHandsAndCoin()
    {
        var game = TestGame.Start();

        // P1: 3 cards + draw for turn 1. P2: 4 cards + The Coin.
        Assert.Equal(4, game.P1().Hand.Count);
        Assert.Equal(5, game.P2().Hand.Count);
        Assert.Equal(TestCards.Coin, game.P2().Hand[^1].Definition);
        Assert.Equal(26, game.P1().Deck.Count);
        Assert.Equal(26, game.P2().Deck.Count);

        Assert.Equal(GamePhase.Playing, game.Phase);
        Assert.Same(game.P1(), game.CurrentPlayer);
        Assert.Equal(1, game.Turn);
        Assert.Equal(1, game.P1().Mana);
        Assert.Equal(0, game.P2().MaxMana);
    }

    [Fact]
    public void EndTurn_PassesTurnAndGrowsMana()
    {
        var game = TestGame.Start();

        game.EndTurn().AssertOk();

        Assert.Same(game.P2(), game.CurrentPlayer);
        Assert.Equal(2, game.Turn);
        Assert.Equal(1, game.P2().Mana);
        Assert.Equal(6, game.P2().Hand.Count);

        game.EndTurn().AssertOk();

        Assert.Same(game.P1(), game.CurrentPlayer);
        Assert.Equal(2, game.P1().MaxMana);
    }

    [Fact]
    public void Mana_CapsAtTen()
    {
        var game = TestGame.Start();

        for (var i = 0; i < 24; i++)
            game.EndTurn().AssertOk();

        Assert.Equal(10, game.P1().MaxMana);
        Assert.Equal(10, game.P2().MaxMana);
    }

    [Fact]
    public void Mana_RefillsAtTurnStart()
    {
        var game = TestGame.Start();
        var raider = game.Give(game.P1(), TestCards.Footman);

        game.PlayCard(raider.Id).AssertOk();
        Assert.Equal(0, game.P1().Mana);

        game.EndTurn();
        game.EndTurn();

        Assert.Equal(2, game.P1().Mana);
    }

    [Fact]
    public void Fatigue_DealsIncreasingDamage()
    {
        // P1 has an empty deck: 3 starting draws + 1 turn draw = 1+2+3+4 damage.
        var game = TestGame.Start(firstDeck: Array.Empty<Cards.CardDefinition>());

        Assert.Equal(4, game.P1().Fatigue);
        Assert.Equal(20, game.P1().Hero.Health);
        Assert.Empty(game.P1().Hand);
    }

    [Fact]
    public void Fatigue_CanEndTheGame()
    {
        var game = TestGame.Start(firstDeck: Array.Empty<Cards.CardDefinition>());

        // Fatigue continues 5, 6, 7... until 30 health is gone.
        while (game.Phase == GamePhase.Playing)
            game.EndTurn();

        Assert.Same(game.P2(), game.Winner);
        Assert.IsType<GameOver>(game.Log[^1]);
    }

    [Fact]
    public void Draw_IntoFullHand_BurnsTheCard()
    {
        var game = TestGame.Start();
        var p1 = game.P1();
        while (p1.Hand.Count < Player.MaxHandSize)
            game.Give(p1, TestCards.Coin);

        game.EndTurn();
        var deckBefore = p1.Deck.Count;
        game.EndTurn();

        Assert.Equal(Player.MaxHandSize, p1.Hand.Count);
        Assert.Equal(deckBefore - 1, p1.Deck.Count);
        Assert.Contains(game.Log, e => e is CardBurned { PlayerIndex: 0 });
    }

    [Fact]
    public void Actions_FailWhenGameNotStarted()
    {
        var game = new Game(new GameSetup
        {
            First = TestDecks.Mage(),
            Second = TestDecks.Warlock(),
            Cards = TestCards.Database,
            CoinId = TestCards.CoinId,
        });

        game.EndTurn().AssertFails("hasn't started");
    }
}
