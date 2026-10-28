using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Tests;

/// <summary>Mechanics added for Mage, Hunter, Rogue, Shaman and Warrior. Made-up cards.</summary>
public class ClassMechanicsTests
{
    private const string CardsJson = """
        { "id": "T_TUTOR", "name": "Tutor", "type": "minion", "cost": 3, "attack": 3, "health": 3,
          "battlecry": [ { "do": "nextCost", "where": { "type": "spell" }, "setTo": 0 } ] },
        { "id": "T_MORPH", "name": "Morph", "type": "spell", "cost": 1, "target": "anyMinion",
          "effects": [ { "do": "transformRandom", "to": "target", "costChange": 2 } ] },
        { "id": "T_RUSH", "name": "Rush", "type": "spell", "cost": 1, "target": "friendlyMinion",
          "effects": [ { "do": "giveKeywords", "keywords": ["charge"], "to": "target" }, { "do": "cantAttackHeroes", "to": "target" } ] },
        // As printed in 2017: "Summon a ... Draw a card. Cast this when drawn."
        { "id": "T_AMBUSH", "name": "Ambush", "type": "spell", "cost": 3, "castWhenDrawn": true, "collectible": false,
          "effects": [ { "do": "summon", "card": "T_RECRUIT" }, { "do": "draw" } ] },
        { "id": "T_BRUISER", "name": "Bruiser", "type": "minion", "cost": 3, "attack": 3, "health": 4,
          "triggers": [ { "on": "turnStart", "effects": [ { "do": "attack", "to": "randomEnemyCharacter" } ] } ] },
        { "id": "T_VENOM", "name": "Venom", "type": "spell", "cost": 1,
          "effects": [ { "do": "giveWeaponKeywords", "keywords": ["poisonous"] } ] },
        { "id": "T_HOUNDS", "name": "Hounds", "type": "spell", "cost": 1,
          "effects": [ { "do": "summon", "card": "T_RECRUIT", "per": "enemyMinions" } ] },
        { "id": "T_BARRAGE", "name": "Barrage", "type": "spell", "cost": 1,
          "effects": [ { "do": "splitDamage", "amount": 3, "each": 3, "among": "enemyHero" } ] },
        { "id": "T_TOUCH", "name": "Touch", "type": "spell", "cost": 1, "target": "anyCharacter",
          "effects": [
            { "do": "damage", "amount": 1, "to": "target" },
            { "do": "summon", "card": "T_RECRUIT", "if": { "all": [ "targetDied", { "target": { "type": "minion" } } ] } }
          ] },
        { "id": "T_STORM", "name": "Storm", "type": "spell", "cost": 1,
          "effects": [ { "do": "damage", "amount": 2, "amountMax": 3, "to": "enemyMinions" } ] },
        { "id": "T_SHADE_COPY", "name": "Shade Copy", "type": "spell", "cost": 1, "target": "friendlyMinion",
          "effects": [ { "do": "copyToHand", "to": "target", "attack": 1, "health": 1, "cost": 1 } ] },
        { "id": "T_CONE", "name": "Cone", "type": "spell", "cost": 1, "target": "anyMinion",
          "effects": [ { "do": "freeze", "to": "targetAndAdjacent" }, { "do": "damage", "amount": 1, "to": "adjacentToTarget" } ] }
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
    public void NextCost_AppliesToTheNextMatchingCardThisTurnOnly()
    {
        var game = Start();
        var first = game.Give(game.P1(), TestCards.Blaze);
        var second = game.Give(game.P1(), TestCards.Blaze);
        var minion = game.Give(game.P1(), TestCards.Brute);

        game.Play(Card("T_TUTOR")).AssertOk();

        Assert.Equal(0, game.GetCost(first));
        Assert.Equal(4, game.GetCost(minion));
        game.P1().Mana = 0;
        game.PlayCard(first.Id, game.P2().Hero.Id).AssertOk();
        Assert.Equal(4, game.GetCost(second));
    }

    [Fact]
    public void TransformRandom_PicksACostTwoHigher()
    {
        var game = Start();
        var footman = game.PutOnBoard(game.P2(), TestCards.Footman);

        game.Play(Card("T_MORPH"), footman).AssertOk();

        Assert.Equal(3, Assert.Single(game.P2().Board).Definition.Cost);
    }

    [Fact]
    public void CantAttackHeroes_ThisTurn()
    {
        var game = Start();
        var brute = game.PutOnBoard(game.P1(), TestCards.Brute, ready: false);
        var enemy = game.PutOnBoard(game.P2(), TestCards.Footman);

        game.Play(Card("T_RUSH"), brute).AssertOk();

        Assert.DoesNotContain(game.P2().Hero, game.GetValidAttackTargets(brute));
        game.Attack(brute.Id, game.P2().Hero.Id).AssertFails();
        game.Attack(brute.Id, enemy.Id).AssertOk();
    }

    [Fact]
    public void CastWhenDrawn()
    {
        var deck = TestGame.Motes(4).Append(Card("T_AMBUSH")).Concat(TestGame.Motes(25));
        var game = Start(deck);

        game.EndTurn().AssertOk();
        game.EndTurn().AssertOk();

        Assert.Contains(game.P1().Board, m => m.Definition.Id == "T_RECRUIT");
        Assert.DoesNotContain(game.P1().Hand, c => c.Definition.Id == "T_AMBUSH");
    }

    [Fact]
    public void CastWhenDrawn_DrawsTheNextCardToo()
    {
        var deck = TestGame.Motes(4).Append(Card("T_AMBUSH")).Concat(TestGame.Motes(25));
        var game = Start(deck);
        var hand = game.P1().Hand.Count;

        game.EndTurn().AssertOk();
        game.EndTurn().AssertOk();

        Assert.Equal(hand + 1, game.P1().Hand.Count); // the Mote after the Ambush
    }

    [Fact]
    public void CastWhenDrawn_TheDrawIsPartOfTheCardsText()
    {
        // In 2017 "Draw a card" is printed on the card (a keyword rule only since patch 12.2), so the
        // card draws however it's cast: here it's played from hand.
        var game = Start();
        var hand = game.P1().Hand.Count;

        game.Play(Card("T_AMBUSH")).AssertOk();

        Assert.Contains(game.P1().Board, m => m.Definition.Id == "T_RECRUIT");
        Assert.Equal(hand + 1, game.P1().Hand.Count);
    }

    [Fact]
    public void CastWhenDrawn_WithoutADrawInItsText_DoesNotDraw()
    {
        var cards = TestCards.With("""
            { "id": "T_TRAP_CARD", "name": "Trap Card", "type": "spell", "cost": 0, "castWhenDrawn": true, "collectible": false,
              "effects": [ { "do": "gainArmor", "amount": 3 } ] }
            """);
        var deck = TestGame.Motes(4).Append(cards.Get("T_TRAP_CARD")).Concat(TestGame.Motes(25));
        var game = TestGame.Start(firstDeck: deck, cards: cards);
        var hand = game.P1().Hand.Count;

        game.EndTurn().AssertOk();
        game.EndTurn().AssertOk();

        Assert.Equal(3, game.P1().Hero.Armor);
        Assert.Equal(hand, game.P1().Hand.Count);
    }

    [Fact]
    public void CastWhenDrawn_WithAFullHand_BurnsWithoutItsEffect()
    {
        // Changed with the rules summary (rules.md S8; Advanced rulebook, Rule Z4 / DC4): a card drawn
        // into a full hand never enters it, so its effect when drawn doesn't happen (Burrowing Mine).
        // Before, the engine cast it anyway.
        var deck = TestGame.Motes(4).Append(Card("T_AMBUSH")).Concat(TestGame.Motes(25));
        var game = Start(deck);
        while (game.P1().Hand.Count < Player.MaxHandSize)
            game.Give(game.P1(), TestCards.Mote);

        game.EndTurn().AssertOk();
        game.EndTurn().AssertOk();

        Assert.DoesNotContain(game.P1().Board, m => m.Definition.Id == "T_RECRUIT");
        Assert.Contains(game.Log, e => e is Events.CardBurned { CardDefinitionId: "T_AMBUSH" });
    }

    [Fact]
    public void ForcedAttack_AtTurnStart()
    {
        var game = Start();
        game.PutOnBoard(game.P1(), Card("T_BRUISER"));

        game.EndTurn().AssertOk();
        game.EndTurn().AssertOk();

        Assert.Equal(27, game.P2().Hero.Health);
    }

    [Fact]
    public void WeaponKeywords()
    {
        var game = Start();
        game.EquipWeapon(game.P1(), TestCards.Dagger);
        game.Play(Card("T_VENOM")).AssertOk();
        var giant = game.PutOnBoard(game.P2(), TestCards.Giant);

        game.Attack(game.P1().Hero.Id, giant.Id).AssertOk();

        Assert.Empty(game.P2().Board);
    }

    [Fact]
    public void SummonPerEnemyMinion_AndMissilesOfThree()
    {
        var game = Start();
        game.PutOnBoard(game.P2(), TestCards.Mote);
        game.PutOnBoard(game.P2(), TestCards.Mote);

        game.Play(Card("T_HOUNDS")).AssertOk();
        game.Play(Card("T_BARRAGE")).AssertOk();

        Assert.Equal(2, game.P1().Board.Count);
        Assert.Equal(21, game.P2().Hero.Health);
    }

    [Fact]
    public void AllCondition()
    {
        var game = Start();
        var mote = game.PutOnBoard(game.P2(), TestCards.Mote);

        game.Play(Card("T_TOUCH"), game.P2().Hero).AssertOk();
        Assert.Empty(game.P1().Board);
        game.Play(Card("T_TOUCH"), mote).AssertOk();
        Assert.Single(game.P1().Board);
    }

    [Fact]
    public void DamageInARange()
    {
        var game = Start();
        var giant = game.PutOnBoard(game.P2(), TestCards.Giant);

        game.Play(Card("T_STORM")).AssertOk();

        Assert.InRange(giant.Health, 4, 5);
    }

    [Fact]
    public void CopyToHand_AtASetSizeAndCost()
    {
        var game = Start();
        var brute = game.PutOnBoard(game.P1(), TestCards.Brute);

        game.Play(Card("T_SHADE_COPY"), brute).AssertOk();

        var copy = Assert.Single(game.P1().Hand);
        Assert.Equal(1, game.GetCost(copy));
        game.P1().Mana = 1;
        game.PlayCard(copy.Id).AssertOk();
        Assert.Equal(1, game.P1().Board.Last().Attack);
        Assert.Equal(1, game.P1().Board.Last().Health);
    }

    [Fact]
    public void TargetAndAdjacentSelectors()
    {
        var game = Start();
        var left = game.PutOnBoard(game.P2(), TestCards.Brute);
        var middle = game.PutOnBoard(game.P2(), TestCards.Brute);
        var right = game.PutOnBoard(game.P2(), TestCards.Brute);

        game.Play(Card("T_CONE"), middle).AssertOk();

        Assert.All(new[] { left, middle, right }, m => Assert.True(m.IsFrozen));
        Assert.Equal(5, middle.Health);
        Assert.Equal(4, left.Health);
        Assert.Equal(4, right.Health);
    }
}
