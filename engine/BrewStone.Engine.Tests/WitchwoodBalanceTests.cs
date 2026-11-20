using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;

namespace BrewStone.Engine.Tests;

/// <summary>
/// Tests for Witchwood final balance changes (patch 11.1.1, May 22 2018).
/// Verifies that nerfed card versions behave correctly compared to release.
/// </summary>
public class WitchwoodBalanceTests
{
    /// <summary>
    /// Test card behavior in two formats (release vs final) using versioned JSON.
    /// Crystal Core and Dark Pact have different effects between patches.
    /// </summary>
    [Fact]
    public void Crystal_Core_makes_minions_5_5_in_release_and_4_4_in_final()
    {
        const string cards = """
            { "set": "TEST", "cards": [
              { "id": "TEST_CORE", "name": "Core", "type": "spell", "cost": 5, "collectible": false,
                "effects": [ { "do": "minionsAreFiveFive" } ],
                "versions": [ { "patch": "11.1.1", "effects": [ { "do": "minionsAreFourFour" } ] } ] },
              { "id": "TEST_MINION", "name": "Minion", "type": "minion", "cost": 3, "attack": 2, "health": 3 }
            ] }
            """;

        var release = TestCards.Database.With(("cards.json", cards));
        var final = TestCards.On(CardDatabase.EmptyAt(new Version(11, 1, 1))).With(("cards.json", cards));

        // Release version: 5/5
        var gameRelease = TestGame.Start(cards: release);
        var minionRelease = gameRelease.PutOnBoard(gameRelease.P1(), release.Get("TEST_MINION"));
        gameRelease.Play(release.Get("TEST_CORE")).AssertOk();
        Assert.Equal(5, minionRelease.Attack);
        Assert.Equal(5, minionRelease.Health);
        Assert.True(gameRelease.P1().MinionsAreFiveFive);
        Assert.False(gameRelease.P1().MinionsAreFourFour);

        // Final version: 4/4
        var gameFinal = TestGame.Start(cards: final);
        var minionFinal = gameFinal.PutOnBoard(gameFinal.P1(), final.Get("TEST_MINION"));
        gameFinal.Play(final.Get("TEST_CORE")).AssertOk();
        Assert.Equal(4, minionFinal.Attack);
        Assert.Equal(4, minionFinal.Health);
        Assert.False(gameFinal.P1().MinionsAreFiveFive);
        Assert.True(gameFinal.P1().MinionsAreFourFour);
    }

    [Fact]
    public void Crystal_Core_affects_summoned_minions_after_playing()
    {
        const string cards = """
            { "set": "TEST", "cards": [
              { "id": "TEST_CORE", "name": "Core", "type": "spell", "cost": 5, "collectible": false,
                "effects": [ { "do": "minionsAreFourFour" } ] },
              { "id": "TEST_MINION", "name": "Minion", "type": "minion", "cost": 3, "attack": 2, "health": 3 }
            ] }
            """;

        var db = TestCards.Database.With(("cards.json", cards));
        var game = TestGame.Start(cards: db);

        // Play Core first
        game.Play(db.Get("TEST_CORE")).AssertOk();

        // Summon minion after
        var minion = game.PutOnBoard(game.P1(), db.Get("TEST_MINION"));

        Assert.Equal(4, minion.Attack);
        Assert.Equal(4, minion.Health);
    }

    [Fact]
    public void Dark_Pact_heals_8_in_release_and_4_in_final()
    {
        const string cards = """
            { "set": "TEST", "cards": [
              { "id": "TEST_PACT", "name": "Pact", "type": "spell", "cost": 1, "target": "friendlyMinion",
                "effects": [ { "do": "destroy", "to": "target" }, { "do": "heal", "amount": 8, "to": "friendlyHero" } ],
                "versions": [ { "patch": "11.1.1", "effects": [ { "do": "destroy", "to": "target" }, { "do": "heal", "amount": 4, "to": "friendlyHero" } ] } ] },
              { "id": "TEST_MINION", "name": "Minion", "type": "minion", "cost": 1, "attack": 1, "health": 1 }
            ] }
            """;

        var release = TestCards.Database.With(("cards.json", cards));
        var final = TestCards.On(CardDatabase.EmptyAt(new Version(11, 1, 1))).With(("cards.json", cards));

        // Release: heals 8
        var gameRelease = TestGame.Start(cards: release);
        var minionRelease = gameRelease.PutOnBoard(gameRelease.P1(), release.Get("TEST_MINION"));
        gameRelease.DealDamage(null, gameRelease.P1().Hero, 10);
        gameRelease.Play(release.Get("TEST_PACT"), minionRelease).AssertOk();
        Assert.Equal(28, gameRelease.P1().Hero.Health);
        Assert.Empty(gameRelease.P1().Board);

        // Final: heals 4
        var gameFinal = TestGame.Start(cards: final);
        var minionFinal = gameFinal.PutOnBoard(gameFinal.P1(), final.Get("TEST_MINION"));
        gameFinal.DealDamage(null, gameFinal.P1().Hero, 10);
        gameFinal.Play(final.Get("TEST_PACT"), minionFinal).AssertOk();
        Assert.Equal(24, gameFinal.P1().Hero.Health);
        Assert.Empty(gameFinal.P1().Board);
    }

    [Fact]
    public void Crystal_Core_4_4_affects_hand_and_deck()
    {
        const string cards = """
            { "set": "TEST", "cards": [
              { "id": "TEST_CORE", "name": "Core", "type": "spell", "cost": 5, "collectible": false,
                "effects": [ { "do": "minionsAreFourFour" } ] },
              { "id": "TEST_MINION", "name": "Minion", "type": "minion", "cost": 1, "attack": 1, "health": 1 }
            ] }
            """;

        var db = TestCards.Database.With(("cards.json", cards));
        var game = TestGame.Start(cards: db);

        // Give minions to hand and deck
        var handMinion = game.Give(game.P1(), db.Get("TEST_MINION"));
        game.ShuffleIntoDeck(game.P1(), db.Get("TEST_MINION"));

        // Play Core
        game.Play(db.Get("TEST_CORE")).AssertOk();

        // Check buffs: minion is 1/1, should become 4/4 (+3/+3)
        Assert.Equal(3, handMinion.BuffAttack);
        Assert.Equal(3, handMinion.BuffHealth);

        var deckMinion = game.P1().Deck.First();
        Assert.Equal(3, deckMinion.BuffAttack);
        Assert.Equal(3, deckMinion.BuffHealth);
    }
}
