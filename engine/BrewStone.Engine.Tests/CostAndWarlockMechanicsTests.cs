using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

/// <summary>
/// Changed costs, discards, graveyards, hero cards, control changes and the other
/// mechanics Warlock needs. All cards here are made up.
/// </summary>
public class CostAndWarlockMechanicsTests
{
    private const string CardsJson = """
        { "id": "T_HOARD_GIANT", "name": "Hoard Giant", "type": "minion", "cost": 10, "attack": 8, "health": 8,
          "costModifiers": [ { "amount": -1, "per": "otherCardsInHand" } ] },
        { "id": "T_CROWD_GIANT", "name": "Crowd Giant", "type": "minion", "cost": 10, "attack": 8, "health": 8,
          "costModifiers": [ { "amount": -1, "per": "minions" } ] },
        { "id": "T_SCAR_GIANT", "name": "Scar Giant", "type": "minion", "cost": 20, "attack": 8, "health": 8,
          "costModifiers": [ { "amount": -1, "per": "heroDamage" } ] },
        { "id": "T_LATECOMER", "name": "Latecomer", "type": "minion", "cost": 5, "attack": 5, "health": 5,
          "costModifiers": [ { "amount": -2, "if": { "enemyControls": { "min": 3 } } } ] },
        { "id": "T_ARMED_FREEBIE", "name": "Armed Freebie", "type": "minion", "cost": 6, "attack": 3, "health": 3,
          "costModifiers": [ { "setTo": 0, "if": "hasWeapon" } ] },
        { "id": "T_PORTAL", "name": "Portal", "type": "minion", "cost": 4, "attack": 0, "health": 4,
          "costAuras": [ { "amount": -2, "where": { "type": "minion" }, "minimum": 1 } ] },
        { "id": "T_TAXMAN", "name": "Taxman", "type": "minion", "cost": 2, "attack": 2, "health": 2,
          "costAuras": [ { "amount": 1, "where": { "type": "minion" }, "player": "both" } ] },

        { "id": "T_IMPLING", "name": "Impling", "type": "minion", "race": "demon", "cost": 1, "attack": 1, "health": 1 },
        { "id": "T_BIG_DEMON", "name": "Big Demon", "type": "minion", "race": "demon", "cost": 6, "attack": 6, "health": 6 },
        { "id": "T_SILVER_GOLEM", "name": "Silver Golem", "type": "minion", "cost": 3, "attack": 3, "health": 3,
          "onDiscard": [ { "do": "summonThis" } ] },
        { "id": "T_FIST", "name": "Fist", "type": "spell", "cost": 4, "target": "anyCharacter",
          "effects": [ { "do": "damage", "amount": 4, "to": "target" } ],
          "onDiscard": [ { "do": "damage", "amount": 4, "to": "enemyHero" } ] },
        { "id": "T_SCRAP_IMP", "name": "Scrap Imp", "type": "minion", "cost": 1, "attack": 1, "health": 1,
          "triggers": [ { "on": "discarded", "effects": [ { "do": "draw" } ] } ] },
        { "id": "T_RAGEHOUND", "name": "Ragehound", "type": "minion", "race": "demon", "cost": 4, "attack": 5, "health": 7,
          "battlecry": [ { "do": "discard", "count": 2 } ] },
        { "id": "T_GRAVE_DINO", "name": "Grave Dino", "type": "minion", "cost": 6, "attack": 5, "health": 3,
          "deathrattle": [ { "do": "resurrect", "from": "discarded", "random": 1 } ] },
        { "id": "T_SKULL", "name": "Skull", "type": "weapon", "cost": 5, "attack": 0, "durability": 3,
          "triggers": [ { "on": "turnStart", "effects": [ { "do": "summonFromHand", "where": { "race": "demon" } } ] } ] },

        { "id": "T_REAVER_KING", "name": "Reaver King", "type": "hero", "class": "warlock", "cost": 10, "health": 30, "armor": 5,
          "heroPower": "T_HP_LEECH", "battlecry": [ { "do": "resurrect", "from": "died", "where": { "race": "demon" } } ] },
        { "id": "T_HP_LEECH", "name": "Leech", "type": "heroPower", "cost": 2, "collectible": false, "keywords": ["lifesteal"],
          "target": "anyCharacter", "effects": [ { "do": "damage", "amount": 3, "to": "target" } ] },
        { "id": "T_PIT_EMPEROR", "name": "Pit Emperor", "type": "minion", "race": "demon", "cost": 9, "attack": 3, "health": 15,
          "battlecry": [ { "do": "replaceHero", "card": "T_EMPEROR_HERO" }, { "do": "equipWeapon", "card": "T_DAGGER" } ] },
        { "id": "T_EMPEROR_HERO", "name": "Pit Emperor", "type": "hero", "class": "warlock", "health": 15,
          "heroPower": "T_HP_RECRUIT", "collectible": false },

        { "id": "T_ROT", "name": "Rot", "type": "spell", "cost": 1, "target": "enemyMinion",
          "effects": [ { "do": "destroyAtTurnStart", "to": "target" } ] },
        { "id": "T_BETRAYAL", "name": "Betrayal", "type": "spell", "cost": 3, "target": "friendlyMinion",
          "effects": [ { "do": "changeControl", "to": "target", "player": "enemy" } ] },
        { "id": "T_POACHER", "name": "Poacher", "type": "minion", "cost": 3, "attack": 3, "health": 3,
          "battlecry": [ { "do": "changeControl", "to": "randomEnemyMinion", "if": { "enemyControls": { "min": 4 } } } ] },
        { "id": "T_CRYSTAL_EATER", "name": "Crystal Eater", "type": "minion", "cost": 3, "attack": 3, "health": 5,
          "battlecry": [ { "do": "destroyManaCrystals", "amount": 1 } ] },
        { "id": "T_PAGE_EATER", "name": "Page Eater", "type": "minion", "cost": 2, "attack": 2, "health": 3,
          "battlecry": [ { "do": "mill", "player": "enemy" } ] },
        { "id": "T_DARKFLAME", "name": "Darkflame", "type": "spell", "cost": 4, "target": "friendlyMinion",
          "effects": [ { "do": "destroy", "to": "target" }, { "do": "damage", "amountFrom": "targetAttack", "to": "enemyMinions" } ] },
        { "id": "T_DESPERATE", "name": "Desperate", "type": "minion", "cost": 4, "attack": 3, "health": 3,
          "battlecry": [ { "do": "buff", "attack": 3, "health": 3, "to": "self", "if": { "heroHealth": { "max": 15 } } } ] },
        { "id": "T_FELFIRE", "name": "Felfire", "type": "spell", "cost": 2, "target": "anyMinion",
          "effects": [
            { "do": "buff", "attack": 2, "health": 2, "to": "target", "if": { "target": { "race": "demon", "friendly": true } } },
            { "do": "damage", "amount": 2, "to": "target", "if": { "not": { "target": { "race": "demon", "friendly": true } } } }
          ] },
        { "id": "T_DEFILE", "name": "Desecrate", "type": "spell", "cost": 2,
          "effects": [ { "do": "script", "name": "defile" } ] },
        { "id": "T_MIMIC", "name": "Mimic", "type": "minion", "cost": 5, "attack": 3, "health": 3, "target": "anyMinion",
          "battlecry": [ { "do": "becomeCopy", "of": "target" } ] },
        { "id": "T_ECHO_SINGER", "name": "Echo Singer", "type": "minion", "cost": 4, "attack": 3, "health": 4,
          "triggers": [ { "on": "minionSummoned", "scope": "otherFriendlyMinion", "where": { "hasDeathrattle": true },
                          "effects": [ { "do": "triggerDeathrattle", "to": "eventSubject" } ] } ] },
        { "id": "T_GEM_1", "name": "Small Gem", "type": "spell", "cost": 4, "target": "anyMinion",
          "effects": [ { "do": "damage", "amount": 3, "to": "target" } ],
          "handTriggers": [ { "on": "damageTaken", "scope": "friendlyHero", "by": "friendly",
                              "effects": [ { "do": "transformInHand", "card": "T_GEM_2" } ] } ] },
        { "id": "T_GEM_2", "name": "Big Gem", "type": "spell", "cost": 4, "collectible": false, "target": "anyMinion",
          "effects": [ { "do": "damage", "amount": 5, "to": "target" } ] },
        { "id": "T_SELF_HARM", "name": "Self Harm", "type": "spell", "cost": 0,
          "effects": [ { "do": "damage", "amount": 2, "to": "friendlyHero" } ] },
        { "id": "T_HOLLOW_LORD", "name": "Hollow Lord", "type": "minion", "cost": 9, "attack": 3, "health": 9,
          "deathrattle": [ { "do": "summon", "card": "T_RECRUIT", "count": 3 } ] }
        """;

    private static readonly CardDatabase Cards = TestCards.With(CardsJson);

    private static CardDefinition Card(string id) => Cards.Get(id);

    private static Game Start(IEnumerable<CardDefinition>? firstDeck = null)
    {
        var game = TestGame.Start(firstDeck: firstDeck, cards: Cards);
        game.P1().Hand.Clear();
        return game;
    }

    #region Costs

    [Fact]
    public void CostModifier_CountsOtherCardsInHand()
    {
        var game = Start();
        var giant = game.Give(game.P1(), Card("T_HOARD_GIANT"));
        Assert.Equal(10, game.GetCost(giant));

        game.Give(game.P1(), TestCards.Mote);
        game.Give(game.P1(), TestCards.Mote);
        game.Give(game.P1(), TestCards.Mote);

        Assert.Equal(7, game.GetCost(giant));
        Assert.Equal(10, giant.Cost); // the printed cost doesn't change
    }

    [Fact]
    public void CostModifier_CountsMinionsAndHeroDamage()
    {
        var game = Start();
        var crowd = game.Give(game.P1(), Card("T_CROWD_GIANT"));
        var scar = game.Give(game.P1(), Card("T_SCAR_GIANT"));
        game.PutOnBoard(game.P1(), TestCards.Mote);
        game.PutOnBoard(game.P2(), TestCards.Mote);
        game.PutOnBoard(game.P2(), TestCards.Mote);
        game.DealDamage(null, game.P1().Hero, 12);

        Assert.Equal(7, game.GetCost(crowd));
        Assert.Equal(8, game.GetCost(scar));
    }

    [Fact]
    public void CostModifier_WithConditionAndSetTo()
    {
        var game = Start();
        var latecomer = game.Give(game.P1(), Card("T_LATECOMER"));
        var freebie = game.Give(game.P1(), Card("T_ARMED_FREEBIE"));
        Assert.Equal(5, game.GetCost(latecomer));
        Assert.Equal(6, game.GetCost(freebie));

        for (var i = 0; i < 3; i++)
            game.PutOnBoard(game.P2(), TestCards.Mote);
        game.EquipWeapon(game.P1(), TestCards.Dagger);

        Assert.Equal(3, game.GetCost(latecomer));
        Assert.Equal(0, game.GetCost(freebie));
    }

    [Fact]
    public void CostAura_ReducesFriendlyMinions_ButNotBelowMinimum()
    {
        var game = Start();
        var portal = game.PutOnBoard(game.P1(), Card("T_PORTAL"));
        var brute = game.Give(game.P1(), TestCards.Brute);
        var footman = game.Give(game.P1(), TestCards.Footman);
        var blaze = game.Give(game.P1(), TestCards.Blaze);
        var enemyBrute = game.Give(game.P2(), TestCards.Brute);

        Assert.Equal(2, game.GetCost(brute));
        Assert.Equal(1, game.GetCost(footman)); // 1 stays 1
        Assert.Equal(4, game.GetCost(blaze));
        Assert.Equal(4, game.GetCost(enemyBrute));

        game.Silence(portal);
        Assert.Equal(4, game.GetCost(brute));
    }

    [Fact]
    public void CostAura_PlayingSpendsTheChangedCost()
    {
        var game = Start();
        game.PutOnBoard(game.P1(), Card("T_PORTAL"));
        game.P1().SetMana(2);
        var brute = game.Give(game.P1(), TestCards.Brute);

        game.PlayCard(brute.Id).AssertOk();

        Assert.Equal(0, game.P1().Mana);
    }

    [Fact]
    public void CostAura_IncreaseForBothPlayers_StopsYouPlaying()
    {
        var game = Start();
        game.PutOnBoard(game.P2(), Card("T_TAXMAN"));
        game.P1().SetMana(1);
        var footman = game.Give(game.P1(), TestCards.Footman);
        var spell = game.Give(game.P2(), TestCards.Blaze);

        Assert.Equal(2, game.GetCost(footman));
        Assert.Equal(4, game.GetCost(spell));
        game.PlayCard(footman.Id).AssertFails("Not enough mana");
    }

    #endregion

    #region Discard and graveyard

    [Fact]
    public void Discard_RunsOnDiscardAndDiscardTriggers()
    {
        var game = Start();
        game.PutOnBoard(game.P1(), Card("T_SCRAP_IMP"));
        game.Give(game.P1(), Card("T_SILVER_GOLEM"));
        game.Give(game.P1(), Card("T_FIST"));
        var deckBefore = game.P1().Deck.Count;

        game.Play(Card("T_RAGEHOUND")).AssertOk();

        Assert.Contains(game.P1().Board, m => m.Definition.Id == "T_SILVER_GOLEM");
        Assert.Equal(26, game.P2().Hero.Health);
        Assert.Equal(2, game.P1().Discarded.Count);
        Assert.Equal(deckBefore - 2, game.P1().Deck.Count); // Scrap Imp drew for each discard
        Assert.Equal(2, game.P1().Hand.Count);
    }

    [Fact]
    public void Resurrect_FromDiscarded_SummonsADiscardedMinion()
    {
        var game = Start();
        game.Give(game.P1(), Card("T_BIG_DEMON"));
        game.Play(Card("T_RAGEHOUND")).AssertOk();
        var dino = game.PutOnBoard(game.P1(), Card("T_GRAVE_DINO"));

        game.Destroy(dino);
        game.Settle();

        Assert.Contains(game.P1().Board, m => m.Definition.Id == "T_BIG_DEMON");
    }

    [Fact]
    public void HeroCard_ResurrectsDemons_AddsArmor_AndChangesHeroPower()
    {
        var game = Start();
        var imp = game.PutOnBoard(game.P1(), Card("T_IMPLING"));
        var demon = game.PutOnBoard(game.P1(), Card("T_BIG_DEMON"));
        var mote = game.PutOnBoard(game.P1(), TestCards.Mote);
        game.DealDamage(null, game.P1().Hero, 10);
        foreach (var minion in new[] { imp, demon, mote })
            game.Destroy(minion);
        game.Settle();
        Assert.Equal(3, game.P1().Graveyard.Count);

        game.Play(Card("T_REAVER_KING")).AssertOk();

        Assert.Equal(new[] { "T_IMPLING", "T_BIG_DEMON" }, game.P1().Board.Select(m => m.Definition.Id));
        Assert.Equal("T_REAVER_KING", game.P1().Hero.Definition.Id);
        Assert.Equal(20, game.P1().Hero.Health); // keeps its health
        Assert.Equal(5, game.P1().Hero.Armor);
        Assert.Equal("T_HP_LEECH", game.P1().HeroPower.Id);

        // The new hero power has Lifesteal.
        game.P1().Mana = 2;
        game.UseHeroPower(game.P2().Hero.Id).AssertOk();
        Assert.Equal(27, game.P2().Hero.Health);
        Assert.Equal(23, game.P1().Hero.Health);
    }

    [Fact]
    public void ReplaceHero_FromAMinion_LeavesTheBoardAndSetsHealth()
    {
        var game = Start();

        game.Play(Card("T_PIT_EMPEROR")).AssertOk();

        Assert.Empty(game.P1().Board);
        Assert.DoesNotContain(game.Log, e => e is MinionDied);
        Assert.Equal("T_EMPEROR_HERO", game.P1().Hero.Definition.Id);
        Assert.Equal(15, game.P1().Hero.Health);
        Assert.Equal(15, game.P1().Hero.MaxHealth);
        Assert.Equal("T_HP_RECRUIT", game.P1().HeroPower.Id);
        Assert.NotNull(game.P1().Weapon);
    }

    [Fact]
    public void SummonFromHand_AtTurnStart()
    {
        var game = Start();
        game.Play(Card("T_SKULL")).AssertOk();
        game.Give(game.P1(), TestCards.Brute);
        game.Give(game.P1(), Card("T_BIG_DEMON"));

        game.EndTurn().AssertOk();
        game.EndTurn().AssertOk();

        Assert.Single(game.P1().Board);
        Assert.Equal("T_BIG_DEMON", game.P1().Board[0].Definition.Id);
        Assert.DoesNotContain(game.P1().Hand, c => c.Definition.Id == "T_BIG_DEMON");
    }

    #endregion

    #region Other mechanics

    [Fact]
    public void DestroyAtTurnStart_HappensOnYourNextTurn_UnlessSilenced()
    {
        var game = Start();
        var doomed = game.PutOnBoard(game.P2(), TestCards.Brute);
        var saved = game.PutOnBoard(game.P2(), TestCards.Guard);
        game.Play(Card("T_ROT"), doomed).AssertOk();
        game.Play(Card("T_ROT"), saved).AssertOk();
        game.Silence(saved);

        game.EndTurn().AssertOk();
        Assert.Contains(doomed, game.P2().Board); // survives the opponent's turn
        game.EndTurn().AssertOk();

        Assert.Equal(new[] { saved }, game.P2().Board);
    }

    [Fact]
    public void ChangeControl_GiveAndTake()
    {
        var game = Start();
        var mine = game.PutOnBoard(game.P1(), TestCards.Brute);
        game.Play(Card("T_BETRAYAL"), mine).AssertOk();
        Assert.Equal(game.P2(), mine.Controller);
        Assert.Contains(mine, game.P2().Board);

        game.Play(Card("T_POACHER")).AssertOk();
        Assert.Single(game.P2().Board); // only 1 enemy minion, nothing taken

        for (var i = 0; i < 3; i++)
            game.PutOnBoard(game.P2(), TestCards.Mote);
        game.Play(Card("T_POACHER")).AssertOk();
        Assert.Equal(3, game.P2().Board.Count);
        Assert.Equal(3, game.P1().Board.Count);
        Assert.True(game.P1().Board.Last().IsSummoningSick);
    }

    [Fact]
    public void DestroyManaCrystals_AndMill()
    {
        var game = Start();
        game.P1().SetMana(5);
        var enemyDeck = game.P2().Deck.Count;

        game.Play(Card("T_CRYSTAL_EATER")).AssertOk();
        game.Play(Card("T_PAGE_EATER")).AssertOk();

        Assert.Equal(4, game.P1().MaxMana);
        Assert.Equal(enemyDeck - 1, game.P2().Deck.Count);
        Assert.Contains(game.Log, e => e is ManaCrystalsDestroyed);
    }

    [Fact]
    public void DamageFromTargetAttack()
    {
        var game = Start();
        var brute = game.PutOnBoard(game.P1(), TestCards.Brute);
        var enemyGiant = game.PutOnBoard(game.P2(), TestCards.Giant);

        game.Play(Card("T_DARKFLAME"), brute).AssertOk();

        Assert.Empty(game.P1().Board);
        Assert.Equal(3, enemyGiant.Health);
    }

    [Fact]
    public void HeroHealthCondition()
    {
        var game = Start();
        game.Play(Card("T_DESPERATE")).AssertOk();
        Assert.Equal(3, game.P1().Board[0].Attack);

        game.DealDamage(null, game.P1().Hero, 15);
        game.Play(Card("T_DESPERATE")).AssertOk();
        Assert.Equal(6, game.P1().Board[1].Attack);
    }

    [Fact]
    public void TargetCondition_Friendly()
    {
        var game = Start();
        var myDemon = game.PutOnBoard(game.P1(), Card("T_BIG_DEMON"));
        var enemyDemon = game.PutOnBoard(game.P2(), Card("T_BIG_DEMON"));

        game.Play(Card("T_FELFIRE"), myDemon).AssertOk();
        game.Play(Card("T_FELFIRE"), enemyDemon).AssertOk();

        Assert.Equal(8, myDemon.Attack);
        Assert.Equal(8, myDemon.Health);
        Assert.Equal(6, enemyDemon.Attack);
        Assert.Equal(4, enemyDemon.Health);
    }

    [Fact]
    public void Defile_RepeatsWhileSomethingDies()
    {
        var game = Start();
        game.PutOnBoard(game.P1(), TestCards.Mote);   // 1 health
        game.PutOnBoard(game.P2(), TestCards.Guard);  // 2 health
        game.PutOnBoard(game.P2(), TestCards.Shade);  // 3 health
        var brute = game.PutOnBoard(game.P1(), TestCards.Brute); // 5 health

        game.Play(Card("T_DEFILE")).AssertOk();

        Assert.Equal(new[] { brute }, game.P1().Board);
        Assert.Empty(game.P2().Board);
        Assert.Equal(1, brute.Health); // hit 4 times: three deaths, then once more
    }

    [Fact]
    public void BecomeCopy_CopiesBuffsAndDamage()
    {
        var game = Start();
        var original = game.PutOnBoard(game.P2(), TestCards.Brute);
        game.Buff(original, 2, 2);
        game.DealDamage(null, original, 3);

        game.Play(Card("T_MIMIC"), original).AssertOk();

        var copy = Assert.Single(game.P1().Board);
        Assert.Equal("T_BRUTE", copy.Definition.Id);
        Assert.Equal(6, copy.Attack);
        Assert.Equal(4, copy.Health);
        Assert.True(copy.IsSummoningSick);
    }

    [Fact]
    public void TriggerDeathrattle_OnSummon()
    {
        var game = Start();
        game.PutOnBoard(game.P1(), Card("T_ECHO_SINGER"));

        game.Play(Card("T_HOLLOW_LORD")).AssertOk();

        Assert.Equal(5, game.P1().Board.Count);
        Assert.Equal("T_HOLLOW_LORD", game.P1().Board[1].Definition.Id);
        Assert.Equal(3, game.P1().Board.Count(m => m.Definition.Id == "T_RECRUIT"));
    }

    [Fact]
    public void HandTrigger_UpgradesOnlyOnDamageFromYourOwnCards()
    {
        var game = Start();
        var gem = game.Give(game.P1(), Card("T_GEM_1"));

        game.DealDamage(game.P2().Hero, game.P1().Hero, 2); // the enemy's damage doesn't count
        game.Settle();
        Assert.Same(gem, game.P1().Hand.Single());

        game.Play(Card("T_SELF_HARM")).AssertOk();

        var upgraded = Assert.Single(game.P1().Hand);
        Assert.Equal("T_GEM_2", upgraded.Definition.Id);
        game.P1().Mana = 4;
        var target = game.PutOnBoard(game.P2(), TestCards.Brute);
        game.PlayCard(upgraded.Id, target.Id).AssertOk();
        Assert.Equal(0, target.Health);
    }

    #endregion

    #region Loading

    [Theory]
    [InlineData("""{ "id": "T1", "name": "X", "type": "spell", "cost": 1, "costAuras": [ { "amount": -1 } ] }""",
        "only minions can have 'costAuras'")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "minion", "cost": 1, "health": 1, "costModifiers": [ { "setTo": 0, "amount": -1 } ] }""",
        "'setTo' can't be combined")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "minion", "cost": 1, "health": 1, "costModifiers": [ { "per": "minions" } ] }""",
        "needs 'amount' or 'setTo'")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "minion", "cost": 1, "health": 1, "armor": 5 }""",
        "only heroes have 'armor'")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "minion", "cost": 1, "health": 1, "onDiscard": [ { "do": "damage", "amount": 1 } ] }""",
        "have no chosen target")]
    public void BrokenCostOrDiscard_GivesAClearError(string card, string expected)
    {
        var error = Assert.Throws<CardDataException>(() => TestCards.With(card));
        Assert.Contains(expected, error.Message);
    }

    #endregion
}
