using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Tests;

/// <summary>
/// The 2017 cards ship as behaviour only; their stats come from imported data.
/// These tests apply a small hand-written data file in place of a real import.
/// </summary>
internal static class EraCards
{
    private const string Data = """
        { "source": "test data", "cards": [
          { "id": "LOOT_161", "dbfId": 1, "name": "LOOT_161", "type": "minion", "set": "LOOTAPALOOZA", "cost": 5, "attack": 4, "health": 6, "race": "beast" },
          { "id": "ICC_466", "dbfId": 2, "name": "ICC_466", "type": "minion", "set": "ICECROWN", "cost": 4, "attack": 2, "health": 3, "keywords": ["taunt"] },
          { "id": "CS2_146", "dbfId": 3, "name": "CS2_146", "type": "minion", "set": "EXPERT1", "cost": 1, "attack": 2, "health": 1, "race": "pirate", "keywords": ["charge"] },
          { "id": "EX1_509", "dbfId": 4, "name": "EX1_509", "type": "minion", "set": "EXPERT1", "cost": 1, "attack": 1, "health": 2, "race": "murloc" },
          { "id": "EX1_506", "dbfId": 5, "name": "EX1_506", "type": "minion", "set": "EXPERT1", "cost": 2, "attack": 2, "health": 1, "race": "murloc" },
          { "id": "EX1_506a", "dbfId": 6, "name": "EX1_506a", "type": "minion", "set": "EXPERT1", "cost": 1, "attack": 1, "health": 1, "race": "murloc", "collectible": false, "vanilla": true },
          { "id": "EX1_507", "dbfId": 7, "name": "EX1_507", "type": "minion", "set": "EXPERT1", "cost": 3, "attack": 3, "health": 3, "race": "murloc" },
          { "id": "NEW1_017", "dbfId": 8, "name": "NEW1_017", "type": "minion", "set": "EXPERT1", "cost": 1, "attack": 1, "health": 2, "race": "beast" },
          { "id": "EX1_005", "dbfId": 9, "name": "EX1_005", "type": "minion", "set": "EXPERT1", "cost": 5, "attack": 4, "health": 2 },
          { "id": "UNG_928", "dbfId": 10, "name": "UNG_928", "type": "minion", "set": "UNGORO", "cost": 3, "attack": 1, "health": 5, "race": "elemental", "keywords": ["taunt"] },
          { "id": "EX1_049", "dbfId": 11, "name": "EX1_049", "type": "minion", "set": "EXPERT1", "cost": 2, "attack": 3, "health": 2 },
          { "id": "EX1_593", "dbfId": 12, "name": "EX1_593", "type": "minion", "set": "CORE", "cost": 5, "attack": 4, "health": 4 },
          { "id": "EX1_014", "dbfId": 13, "name": "EX1_014", "type": "minion", "set": "EXPERT1", "cost": 3, "attack": 5, "health": 5, "race": "beast", "rarity": "legendary" },
          { "id": "EX1_014t", "dbfId": 14, "name": "EX1_014t", "type": "spell", "set": "EXPERT1", "cost": 1, "collectible": false },
          { "id": "NEW1_020", "dbfId": 15, "name": "NEW1_020", "type": "minion", "set": "EXPERT1", "cost": 2, "attack": 3, "health": 2 },
          { "id": "CS2_179", "dbfId": 16, "name": "CS2_179", "type": "minion", "set": "CORE", "cost": 4, "attack": 3, "health": 5, "keywords": ["taunt"], "vanilla": true },
          { "id": "LOOT_124", "dbfId": 17, "name": "LOOT_124", "type": "minion", "set": "LOOTAPALOOZA", "cost": 3, "attack": 2, "health": 4 }
        ] }
        """;

    private static readonly Lazy<(CardDatabase Database, CardDataReport Report)> Loaded =
        new(() => CardDatabase.Default.WithCardData(("era.json", Data)));

    /// <summary>Built-in behaviour + the test data + the made-up test cards (heroes, coin, spells).</summary>
    public static CardDatabase Database => Combined.Value;

    private static readonly Lazy<CardDatabase> Combined = new(() => TestCards.On(Loaded.Value.Database));

    public static CardDataReport Report => Loaded.Value.Report;

    public static CardDefinition Get(string id) => Database.Get(id);

    public static Game Start() => TestGame.Start(cards: Database);
}

public class Standard2017Tests
{
    [Fact]
    public void BehaviourOnlyCards_WaitForData()
    {
        var cube = CardDatabase.Default.Get("LOOT_161");

        Assert.True(cube.IsAwaitingData);
        Assert.False(cube.IsImplemented);
        Assert.DoesNotContain(cube, CardDatabase.Default.All.Where(Decks.DeckRules.IsDeckable));
    }

    [Fact]
    public void Data_MakesThemPlayable()
    {
        var cube = EraCards.Get("LOOT_161");

        Assert.True(cube.IsImplemented);
        Assert.Equal("LOOT_161", cube.Name); // the test data uses ids as names
        Assert.Equal(5, cube.Cost);
        Assert.Single(cube.Deathrattle);
        Assert.Contains(cube, EraCards.Report.Updated);
    }

    [Fact]
    public void Report_ListsBehaviourWithoutData()
    {
        // Our small test data only covers a few cards; all the others are listed.
        Assert.Contains(EraCards.Report.WithoutData, c => c.Id == "EX1_116");
        Assert.DoesNotContain(EraCards.Report.WithoutData, c => c.Id == "LOOT_161");
    }

    [Fact]
    public void BehaviourFiles_CantContainStats()
    {
        var error = Assert.Throws<CardDataException>(() => CardDatabase.Empty.With(("b.json", """
            { "behaviourOnly": true, "cards": [ { "id": "X", "type": "minion", "cost": 3, "attack": 2, "health": 2 } ] }
            """)));

        Assert.Contains(error.Errors, e => e.Contains("'cost' comes from imported card data"));
    }

    [Fact]
    public void CarnivorousCube()
    {
        var game = EraCards.Start();
        var gang = game.PutOnBoard(game.P1(), EraCards.Get("ICC_466"));

        game.Play(EraCards.Get("LOOT_161"), gang).AssertOk();
        var cube = Assert.Single(game.P1().Board);

        game.Play(TestCards.Blaze, cube).AssertOk();

        Assert.Equal(2, game.P1().Board.Count);
        Assert.All(game.P1().Board, m => Assert.Equal("ICC_466", m.Definition.Id));
    }

    [Fact]
    public void SaroniteChainGang_SummonsACopy()
    {
        var game = EraCards.Start();

        game.Play(EraCards.Get("ICC_466")).AssertOk();

        Assert.Equal(2, game.P1().Board.Count);
        Assert.All(game.P1().Board, m => Assert.True(m.HasTaunt));
    }

    [Fact]
    public void SouthseaDeckhand_HasChargeOnlyWithAWeapon()
    {
        var game = EraCards.Start();

        // The test data claims Charge, like a careless import could: the behaviour says to ignore it.
        game.Play(EraCards.Get("CS2_146")).AssertOk();
        var deckhand = game.P1().Board[0];
        Assert.False(deckhand.CanAttack);

        game.EquipWeapon(game.P1(), TestCards.Dagger);
        game.Settle();
        Assert.True(deckhand.CanAttack);
    }

    [Fact]
    public void Murlocs_WorkTogether()
    {
        var game = EraCards.Start();
        var tidecaller = game.PutOnBoard(game.P1(), EraCards.Get("EX1_509"));

        game.Play(EraCards.Get("EX1_506")).AssertOk(); // Tidehunter + Murloc Scout
        Assert.Equal(3, tidecaller.Attack);

        // Warleader is a murloc too (+1), and gives other murlocs +2 attack.
        game.Play(EraCards.Get("EX1_507")).AssertOk();
        Assert.Equal(6, tidecaller.Attack);
        Assert.Equal(3, game.P1().Board.Single(m => m.Definition.Id == "EX1_506a").Attack);
    }

    [Fact]
    public void HungryCrab_OnlyTargetsMurlocs()
    {
        var game = EraCards.Start();
        var murloc = game.PutOnBoard(game.P2(), EraCards.Get("EX1_509"));
        var wisp = game.PutOnBoard(game.P2(), TestCards.Mote);

        game.Play(EraCards.Get("NEW1_017"), wisp).AssertFails();
        game.Play(EraCards.Get("NEW1_017"), murloc).AssertOk();

        Assert.Equal(new[] { wisp }, game.P2().Board);
        Assert.Equal(3, game.P1().Board[0].Attack);
    }

    [Fact]
    public void BigGameHunter_NeedsSevenAttack()
    {
        var game = EraCards.Start();
        var ogre = game.PutOnBoard(game.P2(), TestCards.Giant);

        // No valid target yet: the battlecry just doesn't happen.
        game.Play(EraCards.Get("EX1_005")).AssertOk();
        game.Buff(ogre, 1, 0);
        game.Play(EraCards.Get("EX1_005"), ogre).AssertOk();

        Assert.Empty(game.P2().Board);
    }

    [Fact]
    public void TarCreeper_IsStrongerOnTheEnemyTurn()
    {
        var game = EraCards.Start();
        var creeper = game.PutOnBoard(game.P1(), EraCards.Get("UNG_928"));

        Assert.Equal(1, creeper.Attack);
        game.EndTurn();
        Assert.Equal(3, creeper.Attack);
    }

    [Fact]
    public void YouthfulBrewmaster_ReturnsAMinion()
    {
        var game = EraCards.Start();
        var nightblade = game.PutOnBoard(game.P1(), EraCards.Get("EX1_593"));

        game.Play(EraCards.Get("EX1_049"), nightblade).AssertOk();

        Assert.Contains(game.P1().Hand, c => c.Definition.Id == "EX1_593");
        game.P1().SetMana(10);
        game.PlayCard(game.P1().Hand.Single(c => c.Definition.Id == "EX1_593").Id).AssertOk();
        Assert.Equal(27, game.P2().Hero.Health);
    }

    [Fact]
    public void KingMukla_GivesBananasThatWork()
    {
        var game = EraCards.Start();

        game.Play(EraCards.Get("EX1_014")).AssertOk();
        game.EndTurn();
        var bananas = game.P2().Hand.Where(c => c.Definition.Id == "EX1_014t").ToList();
        var wisp = game.PutOnBoard(game.P2(), TestCards.Mote);

        Assert.Equal(2, bananas.Count);
        game.PlayCard(bananas[0].Id, wisp.Id).AssertOk();
        Assert.Equal(2, wisp.Attack);
    }

    [Fact]
    public void WildPyromancer_AfterYourSpells()
    {
        var game = EraCards.Start();
        var pyro = game.PutOnBoard(game.P1(), EraCards.Get("NEW1_020"));
        var wisp = game.PutOnBoard(game.P2(), TestCards.Mote);

        game.Play(TestCards.Coin).AssertOk();

        Assert.Empty(game.P2().Board);
        Assert.Equal(1, pyro.Health);
        _ = wisp;
    }

    [Fact]
    public void LoneChampion_OnlyWhenAlone()
    {
        var game = EraCards.Start();

        game.Play(EraCards.Get("LOOT_124")).AssertOk();
        game.Play(EraCards.Get("LOOT_124")).AssertOk();

        var (first, second) = (game.P1().Board[0], game.P1().Board[1]);
        Assert.True(first.HasTaunt && first.HasKeyword(Keyword.DivineShield));
        Assert.False(second.HasTaunt);
    }

    [Fact]
    public void VanillaDataCards_AreUsedAsTheyAre()
    {
        var game = EraCards.Start();

        game.Play(EraCards.Get("CS2_179")).AssertOk();

        Assert.True(game.P1().Board[0].HasTaunt);
    }

    [Fact]
    public void RandomGamesWithEraCards_KeepInvariants()
    {
        // Every implemented card of the test data is used, to shake out crashes.
        var playable = EraCards.Database.All
            .Where(c => c.IsImplemented && c.Collectible && c.Type is CardType.Minion or CardType.Spell or CardType.Weapon)
            .Where(c => c.Set is "LOOTAPALOOZA" or "ICECROWN" or "EXPERT1" or "CORE" or "UNGORO")
            .ToList();

        for (ulong seed = 1; seed <= 100; seed++)
        {
            var rng = new Rng(seed);
            var deck1 = Enumerable.Range(0, 30).Select(_ => rng.Pick(playable)).ToList();
            var deck2 = Enumerable.Range(0, 30).Select(_ => rng.Pick(playable)).ToList();
            var game = new Game(new GameSetup
            {
                First = new PlayerSetup { Name = "A", Hero = TestCards.MageHero, Deck = deck1 },
                Second = new PlayerSetup { Name = "B", Hero = TestCards.WarriorHero, Deck = deck2 },
                Seed = seed,
                Cards = EraCards.Database,
                CoinId = TestCards.CoinId,
            });
            game.Start();
            RandomGame.PlayOut(game, new Rng(seed * 7), checkInvariants: true);
            Assert.Equal(GamePhase.Over, game.Phase);
        }
    }
}
