using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Decks;

namespace BrewStone.Engine.Tests;

/// <summary>
/// Cards that changed between patches ("versions") and card data of a given build: a format's
/// cards work as in its patch and are printed as in its build.
/// </summary>
public class CardVersionTests
{
    [Fact]
    public void Standard_and_wild_generation_use_separate_pools_even_with_one_database()
    {
        var standard = GameFormat.Get("standard-2017-12");
        var wild = GameFormat.Get("wild-2017-12");
        // Artificial cost/race fixtures isolate the query from other cards. Use a
        // real banned id, but do not attempt to model Azure Drake's printed stats.
        var cards = FormatTestCards.Load(standard).With(("pool.json", """
            { "cards": [
              { "id": "EX1_284", "name": "Banned dragon fixture", "set": "EXPERT1", "type": "minion", "cost": 19, "attack": 4, "health": 4, "race": "dragon" },
              { "id": "T_POOL_LEGAL", "name": "Legal", "set": "CORE", "type": "minion", "cost": 19, "attack": 1, "health": 1, "race": "dragon" },
              { "id": "T_POOL_FUTURE", "name": "Future set", "set": "GILNEAS", "type": "minion", "cost": 19, "attack": 1, "health": 1, "race": "dragon" },
              { "id": "T_POOL_TOKEN", "name": "Token", "set": "CORE", "type": "minion", "cost": 19, "attack": 1, "health": 1, "race": "dragon", "collectible": false },
              { "id": "T_GENERATE", "name": "Generate", "type": "spell", "cost": 0, "collectible": false,
                "effects": [ { "do": "addRandomToHand", "where": { "race": "dragon", "cost": 19 } } ] }
            ] }
            """)).WithCardData(("drake.json", """
            { "build": "22611", "cards": [
              { "id": "EX1_284", "name": "Banned Classic dragon", "set": "EXPERT1", "type": "minion", "cost": 19,
                "attack": 4, "health": 4, "race": "dragon" }
            ] }
            """)).Database;
        var filter = new Filter { Race = Race.Dragon, Cost = 19 };
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var a = TestGame.Start(cards: cards, format: standard, seed: seed, firstDeck: Array.Empty<CardDefinition>());
            var b = TestGame.Start(cards: cards, format: wild, seed: seed, firstDeck: Array.Empty<CardDefinition>());
            Assert.Equal(new[] { "T_POOL_LEGAL" }, a.RandomCardPool(filter).Select(c => c.Id));
            Assert.Equal(new[] { "EX1_284", "T_POOL_FUTURE", "T_POOL_LEGAL" }, b.RandomCardPool(filter).Select(c => c.Id));
            b.Play(cards.Get("T_GENERATE")).AssertOk();
            a.Play(cards.Get("T_GENERATE")).AssertOk();
            Assert.Equal("T_POOL_LEGAL", Assert.Single(a.P1().Hand).Definition.Id);
            Assert.Contains(Assert.Single(b.P1().Hand).Definition.Id, new[] { "EX1_284", "T_POOL_FUTURE", "T_POOL_LEGAL" });
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Loading_snapshots_in_either_order_preserves_stats_and_behaviour(bool laterFirst)
    {
        var early = GameFormat.Get("standard-2017-12");
        var late = GameFormat.Get("standard-2018-03");
        var firstFormat = laterFirst ? late : early;
        var secondFormat = laterFirst ? early : late;
        var source = CardDatabase.ForFormat(firstFormat);
        var first = FormatTestCards.Load(firstFormat);
        var firstCreeper = first.Get("LOOT_149");
        var second = FormatTestCards.Load(secondFormat);

        // Keep both games alive and alternate actions after both databases were loaded.
        var a = TestGame.Start(cards: first, format: firstFormat, firstDeck: Array.Empty<CardDefinition>());
        var b = TestGame.Start(cards: second, format: secondFormat, firstDeck: Array.Empty<CardDefinition>());
        a.Play(first.Get("CFM_020")).AssertOk();
        b.Play(second.Get("CFM_020")).AssertOk();
        Assert.Equal(laterFirst ? 1 : 0, a.GetHeroPowerCost(a.P1()));
        Assert.Equal(laterFirst ? 0 : 1, b.GetHeroPowerCost(b.P1()));
        a.Play(firstCreeper).AssertOk();
        b.Play(second.Get("LOOT_149")).AssertOk();
        Assert.Equal(laterFirst ? 2 : 5, a.P1().Board.Last().Attack);
        Assert.Equal(laterFirst ? 5 : 2, b.P1().Board.Last().Attack);
        Assert.Same(firstCreeper, first.Get("LOOT_149"));
        Assert.Equal(laterFirst ? 2 : 5, firstCreeper.Attack);
        Assert.True(source.Get("LOOT_149").IsAwaitingData);
        Assert.Null(source.DataBuild);
        Assert.Equal(firstFormat.Build, first.DataBuild);
        Assert.Equal(secondFormat.Build, second.DataBuild);
    }

    private const string Nerfed = """
        { "set": "TEST", "cards": [
          { "id": "TV_1", "name": "Nerfed", "type": "minion", "cost": 2, "attack": 3, "health": 2, "text": "base",
            "versions": [
              { "patch": "10.2.0.23180", "cost": 3, "text": "first nerf" },
              { "patch": "11.1.1.24589", "attack": 1, "text": "second nerf" } ] } ] }
        """;

    private static CardDefinition NerfedAt(string? patch)
    {
        var empty = patch is null ? CardDatabase.Empty : CardDatabase.EmptyAt(Version.Parse(patch));
        return empty.With(("nerfed.json", Nerfed)).Get("TV_1");
    }

    [Theory]
    [InlineData(null, 2, 3, "base")]
    [InlineData("10.0.0.22611", 2, 3, "base")]
    [InlineData("10.2.0.23180", 3, 3, "first nerf")]
    [InlineData("10.4.0.23576", 3, 3, "first nerf")]
    [InlineData("11.1.1.24589", 3, 1, "second nerf")]
    [InlineData("13.4.0.29349", 3, 1, "second nerf")]
    public void Versions_ApplyUpToThePatch(string? patch, int cost, int attack, string text)
    {
        var card = NerfedAt(patch);

        Assert.Equal(cost, card.Cost);
        Assert.Equal(attack, card.Attack);
        Assert.Equal(text, card.Text);
    }

    [Fact]
    public void Versions_CanChangeBehaviour()
    {
        const string json = """
            { "set": "TEST", "cards": [
              { "id": "TV_2", "name": "Bolt", "type": "spell", "cost": 1, "target": "anyCharacter",
                "effects": [ { "do": "damage", "amount": 3, "to": "target" } ],
                "versions": [ { "patch": "10.2", "effects": [ { "do": "damage", "amount": 2, "to": "target" } ] } ] } ] }
            """;
        var before = TestCards.Database.With(("bolt.json", json));
        var after = TestCards.On(CardDatabase.EmptyAt(new Version(10, 4))).With(("bolt.json", json));

        var game = TestGame.Start(cards: before);
        game.Play(before.Get("TV_2"), game.P2().Hero).AssertOk();
        Assert.Equal(27, game.P2().Hero.Health);

        game = TestGame.Start(cards: after);
        game.Play(after.Get("TV_2"), game.P2().Hero).AssertOk();
        Assert.Equal(28, game.P2().Hero.Health);
    }

    [Theory]
    [InlineData("""[ { "cost": 3 } ]""", "versions[0]: needs a 'patch'")]
    [InlineData("""[ { "patch": "soon", "cost": 3 } ]""", "versions[0]: needs a 'patch'")]
    [InlineData("""[ { "patch": "10.2" } ]""", "versions[0]: changes nothing")]
    [InlineData("""[ { "patch": "10.2", "type": "spell" } ]""", "'type' can't change between versions")]
    [InlineData("""[ { "patch": "11.0", "cost": 3 }, { "patch": "10.2", "cost": 4 } ]""", "must be in patch order")]
    [InlineData("""[ { "patch": "13.0", "atack": 3 } ]""", "TV_3 (X): version 13.0: unknown field 'atack'")]
    [InlineData("""[]""", "'versions' must be a non-empty list")]
    public void BrokenVersions_GiveAClearError(string versions, string expected)
    {
        var json = $$"""{ "set": "TEST", "cards": [ { "id": "TV_3", "name": "X", "type": "minion", "health": 1, "versions": {{versions}} } ] }""";

        // Checked whatever the loaded patch: a mistake in a later version isn't hidden by an earlier patch.
        var error = Assert.Throws<CardDataException>(() => CardDatabase.EmptyAt(new Version(10, 0)).With(("x.json", json)));
        Assert.Contains(error.Errors, e => e.Contains(expected));
    }

    [Fact]
    public void MistakeInTheBase_IsReportedOnce()
    {
        const string json = """
            { "set": "TEST", "cards": [ { "id": "TV_4", "name": "X", "type": "minion", "health": 1, "atack": 1,
              "versions": [ { "patch": "10.2", "cost": 1 }, { "patch": "11.0", "cost": 2 } ] } ] }
            """;

        var error = Assert.Throws<CardDataException>(() => CardDatabase.Empty.With(("x.json", json)));
        Assert.Single(error.Errors, e => e.Contains("unknown field 'atack'"));
    }

    [Fact]
    public void DataFiles_CantHaveVersions()
    {
        const string json = """
            { "build": "22611", "cards": [ { "id": "TV_5", "name": "X", "type": "minion", "health": 1,
              "versions": [ { "patch": "10.2", "health": 2 } ] } ] }
            """;

        var error = Assert.Throws<CardDataException>(() => CardDatabase.Empty.WithCardData(("data.json", json)));
        Assert.Contains(error.Errors, e => e.Contains("a data file is already from one game build"));
    }

    [Fact]
    public void BuiltInCards_LoadForEveryFormat()
    {
        foreach (var format in GameFormat.BuiltIn)
        {
            var cards = CardDatabase.ForFormat(format);
            Assert.Equal(RuleSet.ParsePatch(format.Patch), cards.Patch);
            Assert.True(cards.Count > 200);
        }

        Assert.Same(CardDatabase.Default, CardDatabase.ForPatch(RuleSet.Earliest));
    }

    [Theory]
    [InlineData("""{ "build": "23576", "cards": [] }""", "23576")]
    [InlineData("""{ "source": "HearthstoneJSON 22611 ruRU", "cards": [] }""", "22611")]
    [InlineData("""{ "source": "my own cards", "cards": [] }""", null)]
    public void CardData_KnowsItsBuild(string json, string? build)
    {
        var (cards, _) = CardDatabase.Empty.WithCardData(("data.json", json));

        Assert.Equal(build, cards.DataBuild);
    }

    [Fact]
    public void Importer_WritesTheBuild()
    {
        var json = HearthstoneJsonConverter.Convert(HsJsonSample.English, source: "sample", build: "23576").Json;

        var (cards, _) = CardDatabase.Default.WithCardData(("sample.json", json));

        Assert.Equal("23576", cards.DataBuild);
    }

    [Fact]
    public void CardDataOfDifferentBuilds_CantBeMixed()
    {
        var error = Assert.Throws<CardDataException>(() => CardDatabase.Empty.WithCardData(
            ("a.json", """{ "build": "22611", "cards": [] }"""),
            ("b.json", """{ "build": "23576", "cards": [] }""")));
        Assert.Contains(error.Errors, e => e.Contains("from different game builds: 22611, 23576"));

        var (cards, _) = CardDatabase.Empty.WithCardData(("a.json", """{ "build": "22611", "cards": [] }"""));
        error = Assert.Throws<CardDataException>(() => cards.WithCardData(("b.json", """{ "build": "23576", "cards": [] }""")));
        Assert.Contains(error.Errors, e => e.Contains("already applied"));
    }

    [Fact]
    public void BehaviourFiles_HaveNoBuild()
    {
        var error = Assert.Throws<CardDataException>(() => CardDatabase.Empty.With(("x.json", """{ "build": "22611", "cards": [] }""")));
        Assert.Contains(error.Errors, e => e.Contains("only data files have a 'build'"));
    }

    [Fact]
    public void Game_RefusesCardsOfAnotherPatch()
    {
        var format = GameFormat.Parse("""{ "id": "later", "name": "Later", "patch": "10.4.0.23576", "build": "23576" }""");

        var error = Assert.Throws<ArgumentException>(() => TestGame.Start(cards: CardDatabase.Default, format: format));
        Assert.Contains("loaded for patch 10.0.0.22611, but format 'later' is from patch 10.4.0.23576", error.Message);
    }

    [Fact]
    public void Game_RefusesCardDataOfAnotherBuild()
    {
        var json = HearthstoneJsonConverter.Convert(HsJsonSample.English, source: "sample", build: "23576").Json;
        var (cards, _) = CardDatabase.Default.WithCardData(("sample.json", json));

        var error = Assert.Throws<ArgumentException>(() => TestGame.Start(cards: cards, format: GameFormat.Get("standard-2017-12")));
        Assert.Contains("card data is from build 23576, but format 'standard-2017-12' needs build 22611", error.Message);
    }
}
