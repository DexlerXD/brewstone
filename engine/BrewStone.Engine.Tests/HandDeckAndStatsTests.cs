using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Tests;

/// <summary>Setting stats, buffs in hand and deck, cards that act from hand or deck. Made-up cards.</summary>
public class HandDeckAndStatsTests
{
    private const string CardsJson = """
        { "id": "T_LEVEL", "name": "Level", "type": "spell", "cost": 1, "target": "anyMinion",
          "effects": [ { "do": "setStats", "attack": 3, "health": 3, "to": "target" } ] },
        { "id": "T_SWAP", "name": "Swap", "type": "spell", "cost": 1, "target": "anyMinion",
          "effects": [ { "do": "swapStats", "to": "target" } ] },
        { "id": "T_OUTFITTER", "name": "Outfitter", "type": "minion", "cost": 2, "attack": 1, "health": 1,
          "battlecry": [ { "do": "buffHand", "attack": 1, "health": 1 } ] },
        { "id": "T_PRINCE", "name": "Prince", "type": "minion", "cost": 2, "attack": 2, "health": 2,
          "battlecry": [ { "do": "buffDeck", "attack": 1, "health": 1, "if": { "deckHasNo": { "cost": 2 } } } ] },
        { "id": "T_CREEPER", "name": "Creeper", "type": "minion", "cost": 7, "attack": 2, "health": 5,
          "handTriggers": [ { "on": "minionDied", "scope": "anyMinion", "effects": [ { "do": "changeCost", "amount": -1 } ] } ] },
        { "id": "T_DECKHAND", "name": "Deckhand", "type": "minion", "race": "pirate", "cost": 1, "attack": 1, "health": 1 },
        { "id": "T_STOWAWAY", "name": "Stowaway", "type": "minion", "cost": 1, "attack": 1, "health": 1,
          "deckTriggers": [ { "on": "minionPlayed", "scope": "friendlyMinion", "where": { "race": "pirate" },
                              "effects": [ { "do": "summonThis" } ] } ] },
        { "id": "T_REBIRTH", "name": "Rebirth", "type": "spell", "cost": 1, "keywords": ["secret"],
          "triggers": [ { "on": "minionDied", "scope": "friendlyMinion", "effects": [ { "do": "resummon", "to": "eventSubject", "health": 1 } ] } ] },
        { "id": "T_REPENT", "name": "Repent", "type": "spell", "cost": 1, "keywords": ["secret"],
          "triggers": [ { "on": "minionPlayed", "scope": "enemyMinion", "effects": [ { "do": "setStats", "health": 1, "to": "eventSubject" } ] } ] },
        { "id": "T_BORROW", "name": "Borrow", "type": "spell", "cost": 1, "target": "enemyMinion",
          "effects": [ { "do": "changeControl", "to": "target", "untilEndOfTurn": true } ] },
        { "id": "T_RAISE", "name": "Raise", "type": "spell", "cost": 1,
          "effects": [ { "do": "discover", "from": "graveyard", "summon": true } ] },
        { "id": "T_PEEK", "name": "Peek", "type": "spell", "cost": 1,
          "effects": [ { "do": "copyFromDeck", "count": 2 } ] },
        { "id": "T_GEM", "name": "Gem", "type": "spell", "cost": 1,
          "effects": [ { "do": "draw" } ],
          "handTriggers": [ { "on": "afterSpellCast", "effects": [ { "do": "transformInHand", "card": "T_BIG_GEM", "after": 2 } ] } ] },
        { "id": "T_BIG_GEM", "name": "Big Gem", "type": "spell", "cost": 1, "collectible": false,
          "effects": [ { "do": "draw", "count": 3 } ] },
        { "id": "T_FINDER", "name": "Finder", "type": "minion", "cost": 1, "attack": 1, "health": 1,
          "battlecry": [ { "do": "replaceHeroPower", "card": "T_HP_RECRUIT" } ] }
        """;

    private static readonly CardDatabase Cards = TestCards.With(CardsJson);

    private static CardDefinition Card(string id) => Cards.Get(id);

    private static Game Start(IEnumerable<CardDefinition>? firstDeck = null)
    {
        var game = TestGame.Start(firstDeck: firstDeck, cards: Cards);
        game.P1().Hand.Clear();
        return game;
    }

    [Fact]
    public void SetStats_RemovesBuffsAndDamage()
    {
        var game = Start();
        var brute = game.PutOnBoard(game.P2(), TestCards.Brute);
        game.Buff(brute, 2, 2);
        game.DealDamage(null, brute, 4);

        game.Play(Card("T_LEVEL"), brute).AssertOk();

        Assert.Equal(3, brute.Attack);
        Assert.Equal(3, brute.Health);
        Assert.Equal(3, brute.MaxHealth);
    }

    [Fact]
    public void SwapStats()
    {
        var game = Start();
        var giant = game.PutOnBoard(game.P2(), TestCards.Giant);

        game.Play(Card("T_SWAP"), giant).AssertOk();

        Assert.Equal(7, giant.Attack);
        Assert.Equal(6, giant.Health);
    }

    [Fact]
    public void HandBuffs_StayOnTheMinion()
    {
        var game = Start();
        var footman = game.Give(game.P1(), TestCards.Footman);
        game.Give(game.P1(), TestCards.Blaze);

        game.Play(Card("T_OUTFITTER")).AssertOk();
        game.P1().Mana = 10;
        game.PlayCard(footman.Id).AssertOk();

        var minion = game.P1().Board.Last();
        Assert.Equal(3, minion.Attack);
        Assert.Equal(2, minion.Health);
    }

    [Fact]
    public void DeckBuff_WhenTheDeckHasNoTwoCostCards()
    {
        var game = Start(); // the deck is all 0-cost Motes
        game.Play(Card("T_PRINCE")).AssertOk();

        Assert.All(game.P1().Deck, c => Assert.Equal(1, c.BuffAttack));
        game.EndTurn().AssertOk();
        game.EndTurn().AssertOk();
        var drawn = game.P1().Hand.Last();
        game.PlayCard(drawn.Id).AssertOk();
        Assert.Equal(2, game.P1().Board.Last().Attack);
    }

    [Fact]
    public void HandTrigger_ChangesTheCardsCost()
    {
        var game = Start();
        var creeper = game.Give(game.P1(), Card("T_CREEPER"));
        var a = game.PutOnBoard(game.P2(), TestCards.Mote);
        var b = game.PutOnBoard(game.P1(), TestCards.Mote);

        game.Destroy(a);
        game.Destroy(b);
        game.Settle();

        Assert.Equal(5, game.GetCost(creeper));
    }

    [Fact]
    public void DeckTrigger_SummonsItselfFromTheDeck()
    {
        var deck = TestGame.Motes(4).Append(Card("T_STOWAWAY")).Concat(TestGame.Motes(25));
        var game = Start(deck);

        game.Play(Card("T_DECKHAND")).AssertOk();

        Assert.Contains(game.P1().Board, m => m.Definition.Id == "T_STOWAWAY");
        Assert.DoesNotContain(game.P1().Deck, c => c.Definition.Id == "T_STOWAWAY");
    }

    [Fact]
    public void Secrets_ResummonAndAfterAMinionIsPlayed()
    {
        var game = Start();
        var brute = game.PutOnBoard(game.P1(), TestCards.Brute);
        game.Play(Card("T_REBIRTH")).AssertOk();
        game.Play(Card("T_REPENT")).AssertOk();
        game.EndTurn().AssertOk();

        game.Play(TestCards.Blaze, brute).AssertOk(); // 6 damage kills the 4/5
        game.Play(TestCards.Giant).AssertOk();

        var reborn = Assert.Single(game.P1().Board);
        Assert.Equal("T_BRUTE", reborn.Definition.Id);
        Assert.Equal(1, reborn.Health);
        Assert.Equal(1, game.P2().Board.Last().Health);
    }

    [Fact]
    public void ReplaceHeroPower()
    {
        var game = Start();
        game.P1().Mana = 3;
        game.UseHeroPower(game.P2().Hero.Id).AssertOk();

        game.Play(Card("T_FINDER")).AssertOk();

        Assert.Equal("T_HP_RECRUIT", game.P1().HeroPower.Id);
        Assert.False(game.P1().HeroPowerUsedThisTurn);
    }

    [Fact]
    public void ControlUntilEndOfTurn_GoesBack()
    {
        var game = Start();
        var brute = game.PutOnBoard(game.P2(), TestCards.Brute);

        game.Play(Card("T_BORROW"), brute).AssertOk();
        Assert.Same(game.P1(), brute.Controller);
        game.Attack(brute.Id, game.P2().Hero.Id).AssertOk(); // it can attack right away

        game.EndTurn().AssertOk();
        Assert.Same(game.P2(), brute.Controller);
        Assert.Contains(brute, game.P2().Board);
    }

    [Fact]
    public void Discover_FromGraveyard_Summons()
    {
        var game = Start();
        var brute = game.PutOnBoard(game.P1(), TestCards.Brute);
        game.Destroy(brute);
        game.Settle();

        game.Play(Card("T_RAISE")).AssertOk();

        Assert.Equal("T_BRUTE", Assert.Single(game.P1().Board).Definition.Id);
    }

    [Fact]
    public void CopyFromDeck_LeavesTheDeckAlone()
    {
        var game = Start();
        var enemyDeck = game.P2().Deck.Count;

        game.Play(Card("T_PEEK")).AssertOk();

        Assert.Equal(2, game.P1().Hand.Count);
        Assert.Equal(enemyDeck, game.P2().Deck.Count);
    }

    [Fact]
    public void Upgrade_AfterSeveralSpells()
    {
        var game = Start();
        var gem = game.Give(game.P1(), Card("T_GEM"));

        game.Play(TestCards.Blaze, game.P2().Hero).AssertOk();
        Assert.Same(gem, game.P1().Hand.First());
        game.Play(TestCards.Blaze, game.P2().Hero).AssertOk();

        Assert.Equal("T_BIG_GEM", game.P1().Hand.First().Definition.Id);
    }
}
