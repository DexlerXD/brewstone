using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

/// <summary>Tests for the building blocks of the card format, using small test-only cards.</summary>
public class EffectLanguageTests
{
    private static Game Start(string cardsJson, out CardDatabase cards, IEnumerable<CardDefinition>? firstDeck = null)
    {
        cards = TestCards.With(cardsJson);
        return TestGame.Start(firstDeck: firstDeck, cards: cards);
    }

    [Fact]
    public void TargetFilter_LimitsValidTargets()
    {
        var game = Start("""
            { "id": "T_HUNT", "name": "Hunter", "type": "spell", "cost": 0,
              "target": { "type": "anyMinion", "where": { "minAttack": 4 } },
              "effects": [ { "do": "destroy", "to": "target" } ] }
            """, out var cards);
        var small = game.PutOnBoard(game.P2(), TestCards.BloodfenRaptor);
        var big = game.PutOnBoard(game.P2(), TestCards.ChillwindYeti);

        game.Play(cards.Get("T_HUNT"), small).AssertFails("Invalid target");
        game.Play(cards.Get("T_HUNT"), big).AssertOk();

        Assert.Equal(new[] { small }, game.P2().Board);
    }

    [Fact]
    public void SelectorWithFilterAndRandom()
    {
        var game = Start("""
            { "id": "T_SNIPE", "name": "Snipe", "type": "spell", "cost": 0,
              "effects": [ { "do": "destroy", "to": { "from": "enemyMinions", "where": { "maxAttack": 2 }, "random": 1 } } ] }
            """, out var cards);
        game.PutOnBoard(game.P2(), TestCards.ChillwindYeti);
        game.PutOnBoard(game.P2(), TestCards.Wisp);
        game.PutOnBoard(game.P2(), TestCards.Wisp);

        game.Play(cards.Get("T_SNIPE")).AssertOk();

        Assert.Equal(2, game.P2().Board.Count);
        Assert.Contains(game.P2().Board, m => m.Definition == TestCards.ChillwindYeti);
    }

    [Theory]
    [InlineData("""{ "holding": { "type": "spell" } }""", true)]
    [InlineData("""{ "holding": { "race": "dragon" } }""", false)]
    [InlineData("""{ "control": { "min": 2 } }""", true)]
    [InlineData("""{ "control": { "min": 3 } }""", false)]
    [InlineData("""{ "enemyControls": { "keywords": ["taunt"] } }""", true)]
    [InlineData("""{ "enemyHandSize": { "min": 6 } }""", false)]
    [InlineData("""{ "handSize": { "max": 1 } }""", true)]
    [InlineData("""{ "not": "hasWeapon" }""", true)]
    [InlineData("\"enemyHasWeapon\"", false)]
    [InlineData("\"isMyTurn\"", true)]
    public void Conditions(string condition, bool expected)
    {
        var game = Start($$"""
            { "id": "T_IF", "name": "Maybe", "type": "spell", "cost": 0,
              "effects": [ { "do": "gainArmor", "amount": 1, "if": {{condition}} } ] }
            """, out var cards);
        game.P1().Hand.Clear();
        game.Give(game.P1(), TestCards.Fireball);
        game.PutOnBoard(game.P1(), TestCards.Wisp);
        game.PutOnBoard(game.P1(), TestCards.Wisp);
        game.PutOnBoard(game.P2(), TestCards.Voidwalker);

        game.Play(cards.Get("T_IF")).AssertOk();

        Assert.Equal(expected ? 1 : 0, game.P1().Hero.Armor);
    }

    [Fact]
    public void PlayedLastTurn_LooksAtYourPreviousTurn()
    {
        var game = Start("""
            { "id": "T_ELEM", "name": "Spark", "type": "minion", "cost": 0, "attack": 1, "health": 1, "race": "elemental" },
            { "id": "T_SHAPER", "name": "Shaper", "type": "minion", "cost": 0, "attack": 1, "health": 1,
              "battlecry": [ { "do": "giveKeywords", "keywords": ["taunt"], "to": "self",
                               "if": { "playedLastTurn": { "race": "elemental" } } } ] }
            """, out var cards);

        game.Play(cards.Get("T_SHAPER")).AssertOk();
        game.Play(cards.Get("T_ELEM")).AssertOk();
        Assert.False(game.P1().Board[0].HasTaunt); // the elemental was played after it

        game.EndTurn();
        game.EndTurn();
        game.Play(cards.Get("T_SHAPER")).AssertOk();

        Assert.True(game.P1().Board[^1].HasTaunt);
    }

    [Fact]
    public void ConditionalAura_Enrage()
    {
        var game = Start("""
            { "id": "T_ENRAGE", "name": "Berserker", "type": "minion", "cost": 0, "attack": 2, "health": 3,
              "auras": [ { "attack": 3, "keywords": ["windfury"], "to": "self", "while": "damaged" } ] }
            """, out var cards);
        var berserker = game.PutOnBoard(game.P1(), cards.Get("T_ENRAGE"));

        game.DealDamage(null, berserker, 1);
        Assert.Equal(5, berserker.Attack);
        Assert.True(berserker.HasKeyword(Keyword.Windfury));

        game.Heal(null, berserker, 1);
        Assert.Equal(2, berserker.Attack);
        Assert.False(berserker.HasKeyword(Keyword.Windfury));
    }

    [Fact]
    public void AuraWithFilter_OnlyBuffsMatchingMinions()
    {
        var game = Start("""
            { "id": "T_FISH", "name": "Fish", "type": "minion", "cost": 0, "attack": 1, "health": 1, "race": "murloc" },
            { "id": "T_LEADER", "name": "Fish Boss", "type": "minion", "cost": 0, "attack": 3, "health": 3, "race": "murloc",
              "auras": [ { "attack": 2, "to": { "from": "otherFriendlyMinions", "where": { "race": "murloc" } } } ] }
            """, out var cards);
        var fish = game.PutOnBoard(game.P1(), cards.Get("T_FISH"));
        var wisp = game.PutOnBoard(game.P1(), TestCards.Wisp);
        var leader = game.PutOnBoard(game.P1(), cards.Get("T_LEADER"));

        Assert.Equal(3, fish.Attack);
        Assert.Equal(1, wisp.Attack);
        Assert.Equal(3, leader.Attack);
    }

    [Fact]
    public void TriggerWithFilter_AndCardPlayedEvent()
    {
        var game = Start("""
            { "id": "T_FISH", "name": "Fish", "type": "minion", "cost": 0, "attack": 1, "health": 1, "race": "murloc" },
            { "id": "T_CALLER", "name": "Caller", "type": "minion", "cost": 0, "attack": 1, "health": 2,
              "triggers": [ { "on": "minionSummoned", "scope": "otherFriendlyMinion", "where": { "race": "murloc" },
                              "effects": [ { "do": "buff", "attack": 1, "to": "self" } ] } ] },
            { "id": "T_QUEST", "name": "Adventurer", "type": "minion", "cost": 0, "attack": 2, "health": 2,
              "triggers": [ { "on": "cardPlayed", "effects": [ { "do": "buff", "attack": 1, "health": 1, "to": "self" } ] } ] }
            """, out var cards);
        var caller = game.PutOnBoard(game.P1(), cards.Get("T_CALLER"));
        var adventurer = game.PutOnBoard(game.P1(), cards.Get("T_QUEST"));

        game.Play(cards.Get("T_FISH")).AssertOk();
        game.Play(TestCards.Wisp).AssertOk();
        game.Play(TestCards.TheCoin).AssertOk();

        Assert.Equal(2, caller.Attack);    // only the murloc counted
        Assert.Equal(5, adventurer.Attack); // three cards played
    }

    [Fact]
    public void AttackTrigger_ResolvesBeforeCombat()
    {
        var game = Start("""
            { "id": "T_TILLER", "name": "Tiller", "type": "minion", "cost": 0, "attack": 1, "health": 2,
              "triggers": [ { "on": "attack", "scope": "self", "effects": [ { "do": "damage", "amount": 2, "to": "enemyHero" } ] } ] }
            """, out var cards);
        var tiller = game.PutOnBoard(game.P1(), cards.Get("T_TILLER"));
        var wisp = game.PutOnBoard(game.P2(), TestCards.Wisp);

        game.Attack(tiller.Id, wisp.Id).AssertOk();

        Assert.Equal(28, game.P2().Hero.Health);
        Assert.Empty(game.P2().Board);
    }

    [Fact]
    public void HealedTrigger()
    {
        var game = Start("""
            { "id": "T_WARDEN", "name": "Warden", "type": "minion", "cost": 0, "attack": 1, "health": 2,
              "triggers": [ { "on": "healed", "scope": "any", "effects": [ { "do": "buff", "attack": 2, "to": "self" } ] } ] }
            """, out var cards);
        var warden = game.PutOnBoard(game.P1(), cards.Get("T_WARDEN"));
        game.P2().Hero.Damage = 5;

        game.Heal(null, game.P2().Hero, 3);
        game.Heal(null, game.P2().Hero, 3); // only 2 more to heal
        game.Heal(null, game.P2().Hero, 3); // nothing to heal: no trigger
        game.Settle();

        Assert.Equal(5, warden.Attack);
    }

    [Fact]
    public void Transform_ReplacesTheMinion()
    {
        var game = Start("""
            { "id": "T_SHEEP", "name": "Sheep", "type": "minion", "cost": 1, "attack": 1, "health": 1, "race": "beast", "collectible": false },
            { "id": "T_POLY", "name": "Poly", "type": "spell", "cost": 0, "target": "anyMinion",
              "effects": [ { "do": "transform", "card": "T_SHEEP", "to": "target" } ] }
            """, out var cards);
        var hoarder = game.PutOnBoard(game.P2(), TestCards.LootHoarder);
        game.PutOnBoard(game.P2(), TestCards.Wisp);
        var hand = game.P2().Hand.Count;

        game.Play(cards.Get("T_POLY"), hoarder).AssertOk();

        Assert.Equal("Sheep", game.P2().Board[0].Name);
        Assert.Equal(hand, game.P2().Hand.Count); // no deathrattle
        Assert.Single(game.Log.OfType<MinionTransformed>());
    }

    [Fact]
    public void ReturnToHand_AndCopyToHand()
    {
        var game = Start("""
            { "id": "T_SAP", "name": "Sap", "type": "spell", "cost": 0, "target": "anyMinion",
              "effects": [ { "do": "returnToHand", "to": "target" } ] },
            { "id": "T_MIRROR", "name": "Mirror", "type": "spell", "cost": 0, "target": "anyMinion",
              "effects": [ { "do": "copyToHand", "to": "target" } ] }
            """, out var cards);
        var yeti = game.PutOnBoard(game.P2(), TestCards.ChillwindYeti);
        game.Buff(yeti, 2, 2);
        var enemyHand = game.P2().Hand.Count;
        var myHand = game.P1().Hand.Count;

        game.Play(cards.Get("T_MIRROR"), yeti).AssertOk();
        game.Play(cards.Get("T_SAP"), yeti).AssertOk();

        Assert.Empty(game.P2().Board);
        Assert.Equal(enemyHand + 1, game.P2().Hand.Count);
        Assert.Equal(TestCards.ChillwindYeti, game.P2().Hand[^1].Definition);
        Assert.Equal(myHand + 1, game.P1().Hand.Count);
    }

    [Fact]
    public void SummonCopy_CopiesStatsAndPlacesItNextToTheOriginal()
    {
        var game = Start("""
            { "id": "T_TWINS", "name": "Twins", "type": "minion", "cost": 0, "attack": 2, "health": 2,
              "battlecry": [ { "do": "summonCopy", "to": "self", "count": 2 } ] }
            """, out var cards);
        var right = game.PutOnBoard(game.P1(), TestCards.Wisp);

        game.Play(cards.Get("T_TWINS"), position: 0).AssertOk();

        var board = game.P1().Board;
        Assert.Equal(4, board.Count);
        Assert.All(board.Take(3), m => Assert.Equal("Twins", m.Name));
        Assert.Same(right, board[3]);
    }

    [Fact]
    public void RandomCards_ComeFromImplementedCollectibleCards()
    {
        var game = Start("""
            { "id": "T_FORAGE", "name": "Forager", "type": "spell", "cost": 0,
              "effects": [ { "do": "addRandomToHand", "where": { "type": "minion", "minAttack": 6 }, "count": 3 } ] }
            """, out var cards);
        game.P1().Hand.Clear();

        game.Play(cards.Get("T_FORAGE")).AssertOk();

        // The only collectible 6+ attack minion among the built-in cards.
        Assert.Equal(3, game.P1().Hand.Count);
        Assert.All(game.P1().Hand, c => Assert.Equal(TestCards.BoulderfistOgre, c.Definition));
    }

    [Fact]
    public void SummonRandom_ForTheOpponent()
    {
        var game = Start("""
            { "id": "T_KNIGHT", "name": "Knight", "type": "spell", "cost": 0,
              "effects": [ { "do": "summonRandom", "where": { "cost": 0 }, "player": "enemy" } ] }
            """, out var cards);

        game.Play(cards.Get("T_KNIGHT")).AssertOk();

        Assert.Equal(TestCards.Wisp, Assert.Single(game.P2().Board).Definition);
    }

    [Fact]
    public void ShuffleIntoDeck_AndDrawWithFilter()
    {
        var game = Start("""
            { "id": "T_WEASEL", "name": "Weasel", "type": "spell", "cost": 0,
              "effects": [ { "do": "shuffleIntoDeck", "card": "CS2_029", "count": 2, "player": "enemy" } ] },
            { "id": "T_TUTOR", "name": "Tutor", "type": "spell", "cost": 0,
              "effects": [ { "do": "draw", "where": { "type": "spell" } } ] }
            """, out var cards);
        var deck = game.P2().Deck.Count;

        game.Play(cards.Get("T_WEASEL")).AssertOk();
        Assert.Equal(deck + 2, game.P2().Deck.Count);

        game.EndTurn();
        game.Play(cards.Get("T_TUTOR")).AssertOk();
        Assert.Contains(game.P2().Hand, c => c.Definition == TestCards.Fireball);
    }

    [Fact]
    public void Weapons_CanBeDestroyedAndChanged()
    {
        var game = Start("""
            { "id": "T_OOZE", "name": "Ooze", "type": "spell", "cost": 0, "effects": [ { "do": "destroyWeapon" } ] },
            { "id": "T_CORSAIR", "name": "Corsair", "type": "spell", "cost": 0,
              "effects": [ { "do": "buffWeapon", "durability": -1, "player": "enemy" } ] },
            { "id": "T_GREENSKIN", "name": "Greenskin", "type": "spell", "cost": 0,
              "effects": [ { "do": "buffWeapon", "attack": 1, "durability": 1 } ] }
            """, out var cards);
        game.EquipWeapon(game.P1(), TestCards.WickedKnife);
        game.EquipWeapon(game.P2(), TestCards.ArcaniteReaper);

        game.Play(cards.Get("T_GREENSKIN")).AssertOk();
        Assert.Equal(2, game.P1().Weapon!.Attack);
        Assert.Equal(3, game.P1().Weapon!.Durability);

        game.Play(cards.Get("T_CORSAIR")).AssertOk();
        Assert.Equal(1, game.P2().Weapon!.Durability);
        game.Play(cards.Get("T_CORSAIR")).AssertOk();
        Assert.Null(game.P2().Weapon);

        game.EquipWeapon(game.P2(), TestCards.ArcaniteReaper);
        game.Play(cards.Get("T_OOZE")).AssertOk();
        Assert.Null(game.P2().Weapon);
    }

    [Fact]
    public void ManaCrystals()
    {
        var game = Start("""
            { "id": "T_GROWTH", "name": "Growth", "type": "spell", "cost": 0,
              "effects": [ { "do": "gainManaCrystals", "amount": 1, "empty": true } ] },
            { "id": "T_GOLEM", "name": "Golem", "type": "spell", "cost": 0,
              "effects": [ { "do": "gainManaCrystals", "amount": 1, "player": "enemy" } ] }
            """, out var cards);

        game.Play(cards.Get("T_GROWTH")).AssertOk();
        game.Play(cards.Get("T_GOLEM")).AssertOk();

        Assert.Equal(2, game.P1().MaxMana);
        Assert.Equal(1, game.P1().Mana);
        Assert.Equal(1, game.P2().MaxMana);
    }

    [Fact]
    public void Recruit_SummonsFromTheDeck()
    {
        var deck = TestGame.Wisps(10).Concat(new[] { TestCards.ChillwindYeti }).Concat(TestGame.Wisps(10));
        var game = Start("""
            { "id": "T_RECRUIT", "name": "Recruiter", "type": "spell", "cost": 0,
              "effects": [ { "do": "recruit", "where": { "minCost": 3 } } ] }
            """, out var cards, firstDeck: deck);
        var deckSize = game.P1().Deck.Count;

        game.Play(cards.Get("T_RECRUIT")).AssertOk();
        game.Play(cards.Get("T_RECRUIT")).AssertOk(); // nothing left to recruit

        Assert.Equal(TestCards.ChillwindYeti, Assert.Single(game.P1().Board).Definition);
        Assert.Equal(deckSize - 1, game.P1().Deck.Count);
    }

    [Fact]
    public void RememberedMinion_IsSummonedBack()
    {
        var game = Start("""
            { "id": "T_CUBE", "name": "Cube", "type": "minion", "cost": 0, "attack": 4, "health": 6, "target": "friendlyMinion",
              "battlecry": [ { "do": "destroy", "to": "target", "remember": true } ],
              "deathrattle": [ { "do": "summonRemembered", "count": 2 } ] }
            """, out var cards);
        var yeti = game.PutOnBoard(game.P1(), TestCards.ChillwindYeti);

        game.Play(cards.Get("T_CUBE"), yeti).AssertOk();
        Assert.Equal("Cube", Assert.Single(game.P1().Board).Name);

        game.Destroy(game.P1().Board[0]);
        game.Settle();

        Assert.Equal(2, game.P1().Board.Count);
        Assert.All(game.P1().Board, m => Assert.Equal(TestCards.ChillwindYeti, m.Definition));
    }

    [Fact]
    public void CantAttack_AndElusive()
    {
        var game = Start("""
            { "id": "T_WATCHER", "name": "Watcher", "type": "minion", "cost": 0, "attack": 4, "health": 5, "keywords": ["cantAttack"] },
            { "id": "T_FAERIE", "name": "Faerie", "type": "minion", "cost": 0, "attack": 3, "health": 2, "keywords": ["elusive"] }
            """, out var cards);
        var watcher = game.PutOnBoard(game.P1(), cards.Get("T_WATCHER"));
        var faerie = game.PutOnBoard(game.P2(), cards.Get("T_FAERIE"));

        Assert.False(watcher.CanAttack);
        game.Play(TestCards.Fireball, faerie).AssertFails("Invalid target");
        game.Play(TestCards.ElvenArcher, faerie).AssertOk(); // battlecries can target it
        Assert.Equal(1, faerie.Health);
    }

    [Fact]
    public void ConditionErrors_AreReadable()
    {
        var error = Assert.Throws<CardDataException>(() => TestCards.With("""
            { "id": "T1", "name": "X", "type": "spell", "effects": [ { "do": "draw", "if": { "hodling": {} } } ] },
            { "id": "T2", "name": "Y", "type": "spell", "effects": [ { "do": "draw", "if": "sunny" } ] },
            { "id": "T3", "name": "Z", "type": "spell", "effects": [ { "do": "draw", "where": { "rcae": "murloc" } } ] }
            """));

        Assert.Contains(error.Errors, e => e.Contains("unknown condition 'hodling'"));
        Assert.Contains(error.Errors, e => e.Contains("unknown condition 'sunny'"));
        Assert.Contains(error.Errors, e => e.Contains("unknown field 'rcae'"));
    }
}
