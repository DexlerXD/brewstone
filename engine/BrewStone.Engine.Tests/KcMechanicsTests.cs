using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Tests;

/// <summary>
/// Mulligan, Discover, Adapt, Choose One, Combo, Overload, Secrets and Jade Golems, on made-up cards.
/// </summary>
public class KcMechanicsTests
{
    private const string CardsJson = """
        { "id": "T_SEEKER", "name": "Seeker", "type": "minion", "cost": 2, "attack": 2, "health": 2,
          "battlecry": [ { "do": "discover", "where": { "type": "spell" } } ] },
        { "id": "T_TRACKER", "name": "Tracker", "type": "spell", "cost": 1,
          "effects": [ { "do": "discover", "from": "deck" } ] },

        { "id": "T_SPLIT_SPELL", "name": "Split Spell", "type": "spell", "cost": 2, "chooseOne": ["T_SPLIT_A", "T_SPLIT_B"] },
        { "id": "T_SPLIT_A", "name": "Big Hit", "type": "spell", "cost": 2, "collectible": false, "target": "anyMinion",
          "effects": [ { "do": "damage", "amount": 3, "to": "target" } ] },
        { "id": "T_SPLIT_B", "name": "Small Hit", "type": "spell", "cost": 2, "collectible": false, "target": "anyMinion",
          "effects": [ { "do": "damage", "amount": 1, "to": "target" }, { "do": "draw" } ] },
        { "id": "T_SHIFTER", "name": "Shifter", "type": "minion", "cost": 5, "attack": 4, "health": 4, "chooseOne": ["T_SHIFT_TAUNT", "T_SHIFT_CHARGE"] },
        { "id": "T_SHIFT_TAUNT", "name": "Bear Form", "type": "spell", "cost": 0, "collectible": false,
          "effects": [ { "do": "giveKeywords", "keywords": ["taunt"], "to": "self" } ] },
        { "id": "T_SHIFT_CHARGE", "name": "Cat Form", "type": "spell", "cost": 0, "collectible": false,
          "effects": [ { "do": "giveKeywords", "keywords": ["charge"], "to": "self" } ] },

        { "id": "T_ADAPTER", "name": "Adapter", "type": "minion", "cost": 2, "attack": 2, "health": 2,
          "battlecry": [ { "do": "adapt" } ] },
        { "id": "T_ADAPT_CLAWS", "name": "Sharp Claws", "type": "spell", "cost": 0, "collectible": false, "target": "anyMinion",
          "effects": [ { "do": "buff", "attack": 3, "to": "target" } ] },
        { "id": "T_ADAPT_HIDE", "name": "Thick Hide", "type": "spell", "cost": 0, "collectible": false, "target": "anyMinion",
          "effects": [ { "do": "giveKeywords", "keywords": ["taunt"], "to": "target" } ] },
        { "id": "T_SPORES", "name": "Spores", "type": "spell", "cost": 1, "target": "anyMinion",
          "effects": [ { "do": "giveDeathrattle", "to": "target", "effects": [ { "do": "summon", "card": "T_RECRUIT", "count": 2 } ] } ] },

        { "id": "T_ASSASSIN", "name": "Assassin", "type": "minion", "cost": 3, "attack": 3, "health": 3,
          "target": { "type": "anyCharacter", "if": "combo" },
          "battlecry": [ { "do": "damage", "amount": 2, "to": "target", "if": "combo" } ] },
        { "id": "T_STORM_BOLT", "name": "Storm Bolt", "type": "spell", "cost": 1, "overload": 2, "target": "anyCharacter",
          "effects": [ { "do": "damage", "amount": 3, "to": "target" } ] },
        { "id": "T_RELEASE", "name": "Release", "type": "spell", "cost": 0,
          "effects": [ { "do": "unlockOverload" } ] },

        { "id": "T_NEGATE", "name": "Negate", "type": "spell", "cost": 3, "keywords": ["secret"],
          "triggers": [ { "on": "spellCast", "scope": "enemy", "effects": [ { "do": "counter" } ] } ] },
        { "id": "T_ICE_WALL", "name": "Ice Wall", "type": "spell", "cost": 3, "keywords": ["secret"],
          "triggers": [ { "on": "fatalDamage", "effects": [ { "do": "giveImmune", "to": "friendlyHero" } ] } ] },
        { "id": "T_DECOY", "name": "Decoy", "type": "spell", "cost": 1, "keywords": ["secret"],
          "triggers": [ { "on": "proposedAttack", "scope": "enemy", "effects": [
            { "do": "summon", "card": "T_RECRUIT" }, { "do": "redirectAttack", "to": "lastSummoned" } ] } ] },
        { "id": "T_BLAST_TRAP", "name": "Blast Trap", "type": "spell", "cost": 2, "keywords": ["secret"],
          "triggers": [ { "on": "proposedAttacked", "scope": "friendlyHero", "effects": [ { "do": "damage", "amount": 2, "to": "enemyCharacters" } ] } ] },

        { "id": "T_FLAME_LORD", "name": "Flame Lord", "type": "minion", "cost": 3, "attack": 2, "health": 2,
          "triggers": [ { "on": "cardPlayed", "effects": [ { "do": "summon", "card": "T_RECRUIT" } ] } ] },
        { "id": "T_JADE_1", "name": "Jade Golem", "type": "minion", "cost": 1, "attack": 1, "health": 1, "collectible": false },
        { "id": "T_JADE_CALL", "name": "Jade Call", "type": "spell", "cost": 2,
          "effects": [ { "do": "summonJade", "count": 2 } ] }
        """;

    private static readonly CardDatabase Cards = TestCards.With(CardsJson, """
        "adaptations": ["T_ADAPT_CLAWS", "T_ADAPT_HIDE"], "jadeGolems": ["T_JADE_1"]
        """);

    private static CardDefinition Card(string id) => Cards.Get(id);

    private static Game Start(IPlayerChoices? choices = null, IEnumerable<CardDefinition>? firstDeck = null)
    {
        var game = new Game(new GameSetup
        {
            First = new PlayerSetup { Name = "P1", Hero = TestCards.MageHero, Deck = (firstDeck ?? TestGame.Motes(30)).ToList() },
            Second = new PlayerSetup { Name = "P2", Hero = TestCards.WarlockHero, Deck = TestGame.Motes(30).ToList() },
            Seed = 7,
            ShuffleDecks = false,
            Cards = Cards,
            CoinId = TestCards.CoinId,
            Choices = choices ?? RandomChoices.Instance,
        });
        game.Start();
        game.P1().Hand.Clear();
        return game;
    }

    #region Mulligan

    [Fact]
    public void Mulligan_ReplacesChosenCards_AndShufflesThemBack()
    {
        var deck = new[] { TestCards.Brute, TestCards.Giant, TestCards.Footman }.Concat(TestGame.Motes(27)).ToList();
        var game = new Game(new GameSetup
        {
            First = new PlayerSetup { Name = "P1", Hero = TestCards.MageHero, Deck = deck },
            Second = new PlayerSetup { Name = "P2", Hero = TestCards.WarlockHero, Deck = TestGame.Motes(30).ToList() },
            ShuffleDecks = false,
            Cards = Cards,
            CoinId = TestCards.CoinId,
            Choices = new ScriptedChoices
            {
                OnMulligan = (player, hand) => player.Index == 0
                    ? hand.Where(c => c.Definition != TestCards.Footman).Select(c => c.Id)
                    : Array.Empty<int>(),
            },
        });

        game.Start();

        var hand = game.P1().Hand.Select(c => c.Definition).ToList();
        Assert.Equal(TestCards.Footman, hand[2]);
        Assert.DoesNotContain(TestCards.Brute, hand.Take(3));
        Assert.DoesNotContain(TestCards.Giant, hand.Take(3));
        Assert.Equal(30 - 3 - 1, game.P1().Deck.Count);
        Assert.Contains(game.P1().Deck, c => c.Definition == TestCards.Brute);
        Assert.Equal(5, game.P2().Hand.Count); // kept 4 + The Coin
        var done = game.Log.OfType<MulliganDone>().First();
        Assert.Equal(2, done.ReplacedCardIds.Count);
    }

    #endregion

    #region Choices

    [Fact]
    public void Discover_OffersThreeDifferentSpellsOfYourClass_AndAddsThePick()
    {
        ChoiceRequest? asked = null;
        var game = Start(new ScriptedChoices { OnChoose = (_, request) => { asked = request; return 1; } });

        game.Play(Card("T_SEEKER")).AssertOk();

        Assert.NotNull(asked);
        Assert.Equal(ChoiceKind.Discover, asked!.Kind);
        Assert.Equal(3, asked.Options.Count);
        Assert.Equal(3, asked.Options.Distinct().Count());
        Assert.All(asked.Options, o => Assert.Equal(CardType.Spell, o.Type));
        Assert.All(asked.Options, o => Assert.Contains(o.Class, new[] { CardClass.Neutral, CardClass.Mage }));
        Assert.Equal(asked.Options[1], Assert.Single(game.P1().Hand).Definition);
        Assert.Contains(game.Log, e => e is ChoiceMade { Chosen: 1 });
    }

    [Fact]
    public void Discover_FromDeck_DrawsTheChosenCard()
    {
        // The first four cards are drawn before the test starts.
        var deck = TestGame.Motes(4).Concat(new[] { TestCards.Brute, TestCards.Giant, TestCards.Footman }).Concat(TestGame.Motes(23));
        var game = Start(new ScriptedChoices
        {
            OnChoose = (_, request) => request.Options.ToList().FindIndex(o => o == TestCards.Giant),
        }, deck);

        game.Play(Card("T_TRACKER")).AssertOk();

        Assert.Equal(TestCards.Giant, Assert.Single(game.P1().Hand).Definition);
    }

    [Fact]
    public void SpellsCastByEffects_DontAskThePlayer()
    {
        var deck = TestGame.Motes(4).Concat(new[] { TestCards.Brute, TestCards.Giant, TestCards.Footman }).Concat(TestGame.Motes(23));
        var asked = 0;
        var game = Start(new ScriptedChoices
        {
            OnChoose = (_, _) =>
            {
                asked++;
                return 0;
            },
        }, deck);

        game.CastSpellRandomly(game.P1(), Card("T_TRACKER"));

        Assert.Equal(0, asked);
        Assert.Single(game.P1().Hand); // one of the three, picked at random
        Assert.Contains(game.Log, e => e is Events.ChoiceMade);
    }

    [Fact]
    public void ChooseOne_Spell_UsesTheChosenOption()
    {
        var game = Start();
        var target = game.PutOnBoard(game.P2(), TestCards.Brute);
        var card = game.Give(game.P1(), Card("T_SPLIT_SPELL"));
        game.P1().Mana = 10;

        game.PlayCard(card.Id, target.Id).AssertFails("Choose one");
        game.PlayCard(card.Id, target.Id, option: 5).AssertFails("no such option");
        game.PlayCard(card.Id, target.Id, option: 1).AssertOk();

        Assert.Equal(4, target.Health);
        Assert.Single(game.P1().Hand); // drew a card
    }

    [Fact]
    public void ChooseOne_Minion_OptionAffectsTheMinion()
    {
        var game = Start();
        var card = game.Give(game.P1(), Card("T_SHIFTER"));
        game.P1().Mana = 5;

        game.PlayCard(card.Id, option: 1).AssertOk();

        var minion = Assert.Single(game.P1().Board);
        Assert.True(minion.HasKeyword(Keyword.Charge));
        Assert.False(minion.HasKeyword(Keyword.Taunt));
        Assert.Equal(2, game.GetOptions(card.Definition).Count);
    }

    [Fact]
    public void Adapt_AppliesTheChosenAdaptationToTheMinion()
    {
        var game = Start(new ScriptedChoices
        {
            OnChoose = (_, request) => request.Options.ToList().FindIndex(o => o.Id == "T_ADAPT_HIDE"),
        });

        game.Play(Card("T_ADAPTER")).AssertOk();

        var minion = Assert.Single(game.P1().Board);
        Assert.True(minion.HasKeyword(Keyword.Taunt));
        Assert.Equal(2, minion.Attack);

        // Shown as the adaptation, not as the minion that adapted.
        Assert.Equal("T_ADAPT_HIDE", Assert.Single(minion.Enchantments).SourceCardId);
    }

    [Fact]
    public void GiveDeathrattle_WorksUntilSilenced()
    {
        var game = Start();
        var first = game.PutOnBoard(game.P1(), TestCards.Footman);
        var second = game.PutOnBoard(game.P1(), TestCards.Footman);
        game.Play(Card("T_SPORES"), first).AssertOk();
        game.Play(Card("T_SPORES"), second).AssertOk();
        game.Silence(second);

        game.Destroy(first);
        game.Destroy(second);
        game.Settle();

        Assert.Equal(2, game.P1().Board.Count(m => m.Definition.Id == "T_RECRUIT"));
    }

    #endregion

    #region Combo and Overload

    [Fact]
    public void Combo_OnlyTargetsAfterAnotherCard()
    {
        var game = Start();
        var enemy = game.PutOnBoard(game.P2(), TestCards.Brute);

        game.Play(Card("T_ASSASSIN"), enemy).AssertFails("doesn't take a target");
        game.Play(Card("T_ASSASSIN")).AssertOk(); // no combo: no target, no damage
        game.Play(Card("T_ASSASSIN"), enemy).AssertOk();

        Assert.Equal(3, enemy.Health);
    }

    [Fact]
    public void Overload_LocksCrystalsNextTurn_UntilUnlocked()
    {
        var game = Start();
        game.P1().SetMana(5);
        game.Play(Card("T_STORM_BOLT"), game.P2().Hero).AssertOk();
        Assert.Equal(2, game.P1().Overload);

        game.EndTurn().AssertOk();
        game.EndTurn().AssertOk();

        Assert.Equal(6, game.P1().MaxMana);
        Assert.Equal(4, game.P1().Mana);
        Assert.Equal(2, game.P1().LockedMana);

        game.Play(Card("T_RELEASE")).AssertOk();
        Assert.Equal(6, game.P1().Mana);
    }

    #endregion

    #region Secrets

    [Fact]
    public void Secret_CountersTheOpponentsNextSpell()
    {
        var game = Start();
        game.Play(Card("T_NEGATE")).AssertOk();
        Assert.Single(game.P1().Secrets);
        game.Play(Card("T_NEGATE")).AssertFails("already have that Secret");

        game.EndTurn().AssertOk();
        var blaze = game.Play(TestCards.Blaze, game.P1().Hero);

        blaze.AssertOk();
        Assert.Equal(30, game.P1().Hero.Health);
        Assert.Empty(game.P1().Secrets);
        Assert.Contains(game.Log, e => e is SecretRevealed);
        Assert.Contains(game.Log, e => e is SpellCountered);
    }

    [Fact]
    public void Secret_DoesNothingOnYourOwnTurn()
    {
        var game = Start();
        game.Play(Card("T_NEGATE")).AssertOk();

        game.Play(TestCards.Blaze, game.P2().Hero).AssertOk();

        Assert.Equal(24, game.P2().Hero.Health);
        Assert.Single(game.P1().Secrets);
    }

    [Fact]
    public void Secret_PreventsFatalDamage()
    {
        var game = Start();
        game.Play(Card("T_ICE_WALL")).AssertOk();
        game.DealDamage(null, game.P1().Hero, 27);
        game.EndTurn().AssertOk();

        game.Play(TestCards.Blaze, game.P1().Hero).AssertOk();
        // Immune now: can't even be targeted.
        game.Play(TestCards.Blaze, game.P1().Hero).AssertFails("Immune");

        Assert.Equal(GamePhase.Playing, game.Phase);
        Assert.Equal(3, game.P1().Hero.Health);
        Assert.True(game.P1().Hero.IsImmune);

        game.EndTurn().AssertOk();
        Assert.False(game.P1().Hero.IsImmune);
    }

    [Fact]
    public void Secret_RedirectsTheAttack()
    {
        var game = Start();
        game.Play(Card("T_DECOY")).AssertOk();
        game.EndTurn().AssertOk();
        var attacker = game.PutOnBoard(game.P2(), TestCards.Brawler);

        game.Attack(attacker.Id, game.P1().Hero.Id).AssertOk();

        Assert.Equal(30, game.P1().Hero.Health);
        Assert.Empty(game.P1().Board); // the 1/1 took the hit
        Assert.Contains(game.Log, e => e is AttackRedirected);
    }

    [Fact]
    public void Secret_WhenYourHeroIsAttacked()
    {
        var game = Start();
        game.Play(Card("T_BLAST_TRAP")).AssertOk();
        game.EndTurn().AssertOk();
        var footman = game.PutOnBoard(game.P2(), TestCards.Footman);
        var brute = game.PutOnBoard(game.P2(), TestCards.Brute);

        game.Attack(footman.Id, game.P1().Hero.Id).AssertOk();

        Assert.Equal(30, game.P1().Hero.Health); // the attacker died before combat
        Assert.Equal(28, game.P2().Hero.Health);
        Assert.Equal(3, brute.Health);
    }

    #endregion

    [Fact]
    public void PlayedMinion_KeepsItsPlace_WhenAPlayTriggerSummons()
    {
        var game = Start();
        game.PutOnBoard(game.P1(), Card("T_FLAME_LORD"));
        for (var i = 0; i < 5; i++)
            game.PutOnBoard(game.P1(), TestCards.Mote);

        game.Play(TestCards.Brute).AssertOk();

        Assert.Equal(7, game.P1().Board.Count);
        Assert.Contains(game.P1().Board, m => m.Definition == TestCards.Brute);
        Assert.DoesNotContain(game.P1().Board, m => m.Definition.Id == "T_RECRUIT");
    }

    [Fact]
    public void JadeGolems_GrowEachTime()
    {
        var game = Start();

        game.Play(Card("T_JADE_CALL")).AssertOk();
        game.Play(Card("T_JADE_CALL")).AssertOk();

        Assert.Equal(new[] { 1, 2, 3, 4 }, game.P1().Board.Select(m => m.Attack));
        Assert.Equal(new[] { 1, 2, 3, 4 }, game.P1().Board.Select(m => m.Health));
        Assert.Equal(4, game.P1().JadeGolems);
    }
}
