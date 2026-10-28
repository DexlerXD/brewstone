using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

/// <summary>Rules found wrong while playing, on made-up cards.</summary>
public class GameplayFixTests
{
    private const string CardsJson = """
        { "id": "T_RUNES", "name": "Runes", "type": "spell", "class": "mage", "cost": 3, "keywords": ["secret"],
          "triggers": [ { "on": "minionPlayed", "scope": "enemyMinion", "effects": [ { "do": "damage", "amount": 6, "to": "eventSubject" } ] } ] },
        { "id": "T_POTION", "name": "Potion", "type": "spell", "class": "mage", "cost": 3, "keywords": ["secret"],
          "triggers": [ { "on": "minionPlayed", "scope": "enemyMinion", "effects": [ { "do": "transform", "card": "T_SHEEP", "to": "eventSubject" } ] } ] },
        { "id": "T_SHEEP", "name": "Sheep", "type": "minion", "cost": 1, "attack": 1, "health": 1, "collectible": false },
        { "id": "T_SCROLL", "name": "Scroll", "type": "spell", "class": "mage", "cost": 0, "unplayable": true },
        { "id": "T_SHRINK", "name": "Shrink", "type": "spell", "cost": 1, "target": "anyMinion",
          "effects": [ { "do": "setStats", "attack": 1, "health": 1, "to": "target" } ] },
        { "id": "T_MOURNE", "name": "Mourne", "type": "weapon", "cost": 1, "attack": 9, "durability": 1, "remembersKills": true,
          "deathrattle": [ { "do": "script", "name": "frostmourne" } ] },
        { "id": "T_STONE", "name": "Stone", "type": "spell", "class": "warlock", "cost": 1, "target": "anyMinion",
          "effects": [ { "do": "damage", "amount": 3, "to": "target" } ],
          "handTriggers": [ { "on": "damageTaken", "scope": "friendlyHero", "by": "friendly", "byCard": true,
                              "effects": [ { "do": "transformInHand", "card": "T_STONE2" } ] } ] },
        { "id": "T_STONE2", "name": "Stone II", "type": "spell", "class": "warlock", "cost": 1, "target": "anyMinion", "collectible": false,
          "effects": [ { "do": "damage", "amount": 5, "to": "target" } ] },
        { "id": "T_GIVER", "name": "Giver", "type": "minion", "cost": 1, "attack": 1, "health": 1,
          "battlecry": [ { "do": "addToHand", "card": "T_SHEEP" } ] },
        { "id": "T_SELF_HIT", "name": "Self Hit", "type": "spell", "cost": 0,
          "effects": [ { "do": "damage", "amount": 2, "to": "friendlyHero" } ] },
        { "id": "T_COURIER", "name": "Courier", "type": "minion", "cost": 0, "attack": 1, "health": 1,
          "battlecry": [ { "do": "discover", "classes": ["mage", "warlock", "paladin"] } ] },
        { "id": "T_MAGE_A", "name": "Mage A", "type": "spell", "class": "mage", "cost": 1 },
        { "id": "T_MAGE_B", "name": "Mage B", "type": "spell", "class": "mage", "cost": 1 },
        { "id": "T_LOCK_A", "name": "Lock A", "type": "spell", "class": "warlock", "cost": 1 },
        { "id": "T_PALA_A", "name": "Pala A", "type": "spell", "class": "paladin", "cost": 1 },
        { "id": "T_PALA_SECRET", "name": "Pala Secret", "type": "spell", "class": "paladin", "cost": 1, "keywords": ["secret"],
          "triggers": [ { "on": "minionPlayed", "scope": "enemyMinion", "effects": [ { "do": "draw" } ] } ] },
        { "id": "T_HYDRO", "name": "Hydro", "type": "minion", "class": "paladin", "cost": 0, "attack": 1, "health": 1,
          "battlecry": [ { "do": "discover", "where": { "keywords": ["secret"] } } ] },
        { "id": "T_VAPOR", "name": "Vapor", "type": "spell", "class": "mage", "cost": 0, "keywords": ["secret"],
          "triggers": [ { "on": "proposedAttacked", "scope": "friendlyHero", "causeWhere": { "type": "minion" },
                          "effects": [ { "do": "destroy", "to": "attacker" } ] } ] },
        { "id": "T_AXE", "name": "Axe", "type": "weapon", "cost": 0, "attack": 2, "durability": 2 },
        { "id": "T_DR", "name": "Rattler", "type": "minion", "cost": 1, "attack": 3, "health": 3,
          "deathrattle": [ { "do": "draw" } ] },
        { "id": "T_CALL", "name": "Call", "type": "spell", "cost": 0,
          "effects": [ { "do": "resurrect", "from": "died", "where": { "hasDeathrattle": true }, "random": 2, "attack": 1, "health": 1 } ] }
        """;

    private static readonly CardDatabase Cards = TestCards.With(CardsJson);

    private static CardDefinition Card(string id) => Cards.Get(id);

    [Fact]
    public void A_dead_minion_doesnt_set_off_the_next_secret()
    {
        var game = TestGame.Start(cards: Cards);
        game.Play(Card("T_RUNES")).AssertOk();
        game.Play(Card("T_POTION")).AssertOk();
        game.EndTurn().AssertOk();

        game.Play(TestCards.Brute).AssertOk(); // 4/5: Runes kill it

        Assert.Empty(game.P2().Board);
        Assert.Equal("T_POTION", Assert.Single(game.P1().Secrets).Definition.Id);
    }

    [Fact]
    public void Unplayable_cards_cant_be_played()
    {
        var game = TestGame.Start(cards: Cards);
        game.Play(Card("T_SCROLL")).AssertFails("can't be played");
    }

    [Fact]
    public void Silence_brings_back_the_printed_stats()
    {
        var game = TestGame.Start(cards: Cards);
        var brute = game.PutOnBoard(game.P1(), TestCards.Brute);
        game.Play(Card("T_SHRINK"), brute).AssertOk();
        Assert.Equal((1, 1), (brute.Attack, brute.Health));

        game.Silence(brute);

        Assert.Equal((4, 5), (brute.Attack, brute.Health));
    }

    [Fact]
    public void A_weapon_that_remembers_kills_remembers_the_one_that_breaks_it()
    {
        var game = TestGame.Start(cards: Cards);
        game.Play(Card("T_MOURNE")).AssertOk();
        var victim = game.PutOnBoard(game.P2(), TestCards.Brute);

        game.Attack(game.P1().Hero.Id, victim.Id).AssertOk();

        Assert.Null(game.P1().Weapon);
        Assert.Equal(TestCards.Brute.Id, Assert.Single(game.P1().Board).Definition.Id);
    }

    [Fact]
    public void Triggers_by_cards_ignore_the_hero_power()
    {
        var game = TestGame.Start(cards: Cards, firstHero: TestCards.WarlockHero);
        var stone = game.Give(game.P1(), Card("T_STONE"));
        game.P1().SetMana(10);

        game.UseHeroPower().AssertOk(); // Life Tap: own hero power, not a card
        Assert.Contains(game.P1().Hand, c => c.Definition.Id == "T_STONE");

        game.Play(Card("T_SELF_HIT")).AssertOk();
        Assert.Contains(game.P1().Hand, c => c.Definition.Id == "T_STONE2");
        _ = stone;
    }

    [Fact]
    public void Given_cards_remember_who_made_them()
    {
        var game = TestGame.Start(cards: Cards);
        game.Play(Card("T_GIVER")).AssertOk();

        var sheep = game.P1().Hand.Single(c => c.Definition.Id == "T_SHEEP");
        Assert.Equal("T_GIVER", sheep.CreatedBy);
        Assert.All(game.P1().Hand.Where(c => c != sheep), c => Assert.Null(c.CreatedBy));
        var view = Hosting.GameView.Build(game, 0, false).Me.Hand.Single(c => c.Id == sheep.Id);
        Assert.Equal("T_GIVER", view.CreatedBy!.Id);

        game.P1().SetMana(10);
        game.PlayCard(sheep.Id, null, null).AssertOk();
        Assert.Contains(game.Log, e => e is CardPlayed { CardDefinitionId: "T_SHEEP", CreatedBy: "T_GIVER" });
    }
    private static Game StartChoosing(ChoiceRequest[] asked, CardDefinition hero)
    {
        var game = new Game(new GameSetup
        {
            First = new PlayerSetup { Name = "P1", Hero = hero, Deck = TestGame.Motes(30).ToList() },
            Second = new PlayerSetup { Name = "P2", Hero = TestCards.MageHero, Deck = TestGame.Motes(30).ToList() },
            Seed = 3,
            ShuffleDecks = false,
            Cards = Cards,
            CoinId = TestCards.CoinId,
            Choices = new ScriptedChoices { OnChoose = (_, request) => { asked[0] = request; return 0; } },
        });
        game.Start();
        return game;
    }

    [Fact]
    public void Discovering_from_several_classes_offers_one_card_of_each()
    {
        var asked = new ChoiceRequest[1];
        var game = StartChoosing(asked, TestCards.MageHero);
        game.Play(Card("T_COURIER")).AssertOk();

        Assert.Equal(new[] { CardClass.Mage, CardClass.Warlock, CardClass.Paladin }, asked[0].Options.Select(o => o.Class));
    }

    [Fact]
    public void A_class_without_secrets_discovers_the_cards_own_class()
    {
        var asked = new ChoiceRequest[1];
        var game = StartChoosing(asked, TestCards.WarlockHero);
        game.Play(Card("T_HYDRO")).AssertOk();

        // The only Paladin Secret: no question to ask, it just comes.
        Assert.Equal("T_PALA_SECRET", game.P1().Hand.Last().Definition.Id);
    }

    [Fact]
    public void A_hero_attack_doesnt_set_off_a_secret_for_minion_attacks()
    {
        var game = TestGame.Start(cards: Cards);
        game.Play(Card("T_VAPOR")).AssertOk();
        game.EndTurn().AssertOk();

        game.Play(Card("T_AXE")).AssertOk();
        game.Attack(game.P2().Hero.Id, game.P1().Hero.Id).AssertOk();
        Assert.Single(game.P1().Secrets);

        var brute = game.PutOnBoard(game.P2(), TestCards.Brute);
        game.Attack(brute.Id, game.P1().Hero.Id).AssertOk();
        Assert.Empty(game.P1().Secrets);
        Assert.Empty(game.P2().Board);
    }

    [Fact]
    public void Each_dead_minion_comes_back_once()
    {
        var game = TestGame.Start(cards: Cards);
        var rattler = game.PutOnBoard(game.P1(), Card("T_DR"));
        game.Destroy(rattler);
        game.Settle();

        game.Play(Card("T_CALL")).AssertOk();

        var back = Assert.Single(game.P1().Board);
        Assert.Equal(("T_DR", 1, 1), (back.Definition.Id, back.Attack, back.Health));
    }

    [Fact]
    public void A_card_with_its_own_text_tells_it_when_played()
    {
        var game = TestGame.Start(cards: Cards);
        var potion = game.Give(game.P1(), Card("T_SELF_HIT") with { Text = "Brewed" });
        game.PlayCard(potion.Id, null, null).AssertOk();
        Assert.Contains(game.Log, e => e is CardPlayed { CardDefinitionId: "T_SELF_HIT", Text: "Brewed" });

        game.Play(Card("T_SELF_HIT")).AssertOk();
        Assert.Contains(game.Log, e => e is CardPlayed { CardDefinitionId: "T_SELF_HIT", Text: null });
    }
}
