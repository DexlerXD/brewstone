using BrewStone.Engine.Cards;

namespace BrewStone.Engine.Tests;

public class CardDataTests
{
    [Fact]
    public void BuiltInCards_AreBehaviourWaitingForData()
    {
        var cards = CardDatabase.Default;

        Assert.True(cards.Count > 200);
        Assert.All(cards.All, card => Assert.True(card.IsAwaitingData));
        Assert.Single(cards.Get("CS2_029").OnPlay);
        Assert.Equal(9, cards.All.Count(c => c.Type == CardType.Hero && c.Id.StartsWith("HERO_") && c.HeroPowerId is not null));
    }

    [Fact]
    public void BuiltInCards_NeedDataToPlay()
    {
        var cards = CardDatabase.Default;

        var error = Assert.Throws<ArgumentException>(() => new Game(new GameSetup
        {
            First = new PlayerSetup { Name = "A", Hero = cards.Get("HERO_08"), Deck = Array.Empty<CardDefinition>() },
            Second = new PlayerSetup { Name = "B", Hero = cards.Get("HERO_07"), Deck = Array.Empty<CardDefinition>() },
        }));

        Assert.Contains("Card data isn't loaded", error.Message);
    }

    [Fact]
    public void CustomCard_CanBePlayed()
    {
        var cards = TestCards.With("""
            { "id": "TEST_001", "name": "Ember Imp", "type": "minion", "cost": 1, "attack": 1, "health": 1,
              "target": "enemyCharacter",
              "battlecry": [ { "do": "damage", "amount": 2, "to": "target" } ] }
            """);
        var game = TestGame.Start(cards: cards);

        game.Play(cards.Get("TEST_001"), game.P2().Hero).AssertOk();

        Assert.Equal(28, game.P2().Hero.Health);
    }

    [Fact]
    public void CommentsAndTrailingCommas_AreAllowed()
    {
        var cards = CardDatabase.Default.With(("test.json", """
            // A test set
            {
              "set": "TEST",
              "cards": [
                { "id": "TEST_002", "name": "Plain", "type": "minion", "cost": 1, "attack": 1, "health": 1, },
              ],
            }
            """));

        Assert.True(cards.TryGet("TEST_002", out _));
    }

    [Theory]
    [InlineData("""{ "id": "T1", "name": "X", "type": "spell", "effects": [ { "do": "damge", "amount": 1, "to": "enemyHero" } ] }""",
        "T1 (X): effects[0]: unknown action 'damge'")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "spell", "effects": [ { "do": "damage", "ammount": 1, "to": "enemyHero" } ] }""",
        "unknown field 'ammount'")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "spell", "effects": [ { "do": "damage", "amount": 1 } ] }""",
        "uses 'target', but the card has no 'target' type")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "spell", "target": "anyMinion", "effects": [ { "do": "draw" } ] }""",
        "no effect uses it")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "spell", "target": "anyMinon", "effects": [ { "do": "destroy" } ] }""",
        "unknown value 'anyMinon'")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "minion", "health": 1, "deathrattle": [ { "do": "summon", "card": "NOPE" } ] }""",
        "unknown card 'NOPE'")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "minion", "health": 1, "deathrattle": [ { "do": "summon", "card": "T_BLAZE" } ] }""",
        "card 'T_BLAZE' must be a Minion")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "minion", "health": 1, "deathrattle": [ { "do": "damage", "amount": 1 } ] }""",
        "deathrattles, triggers and 'onDiscard' have no chosen target")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "minion", "attack": 1 }""",
        "a minion needs 'health' above 0")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "minion", "health": 1, "effects": [ { "do": "draw" } ] }""",
        "minions and weapons use 'battlecry'")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "minion", "health": 1, "keywords": ["tuant"] }""",
        "unknown value 'tuant'")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "minion", "health": 1, "triggers": [ { "on": "turnEnd", "effects": [ { "do": "script", "name": "nope" } ] } ] }""",
        "unknown script 'nope'")]
    [InlineData("""{ "id": "T_BLAZE", "name": "Blaze", "type": "spell" }""",
        "duplicate card id 'T_BLAZE'")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "minion", "health": 1, "triggers": [ { "on": "minionDied", "priority": "last", "effects": [ { "do": "draw" } ] } ] }""",
        "'queueIf' and 'priority' are exceptions to the rules")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "minion", "health": 1, "triggers": [ { "on": "minionDied", "queueIf": "isMyTurn", "effects": [ { "do": "draw" } ] } ] }""",
        "'queueIf' and 'priority' are exceptions to the rules")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "minion", "health": 1, "triggers": [ { "on": "minionDied", "priority": "last", "exception": "Redemption", "effects": [ { "do": "draw" } ] } ] }""",
        "'exception' must list exception ids")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "minion", "health": 1, "triggers": [ { "on": "minionDied", "priority": "first", "exception": "E1", "effects": [ { "do": "draw" } ] } ] }""",
        "unknown value 'first'")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "spell", "effects": [ { "do": "script", "name": "shadowform", "cards": ["T_RECRUIT"] } ] }""",
        "script 'shadowform' needs 2 card ids in 'cards', got 1")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "spell", "effects": [ { "do": "script", "name": "spreadingPlague", "cards": ["T_NOPE"] } ] }""",
        "unknown card 'T_NOPE'")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "spell", "effects": [ { "do": "script", "name": "defile", "cards": ["T_RECRUIT"] } ] }""",
        "script 'defile' takes no 'cards'")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "spell", "effects": [ { "do": "script", "name": "kazakus", "cards": ["T_RECRUIT", "T_RECRUIT", "T_RECRUIT", "T_RECRUIT", "T_RECRUIT", "T_RECRUIT"], "groups": ["a", "b", "c"] } ] }""",
        "unknown card group 'a'")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "minion", "health": 1, "battlecry": [ { "do": "adapt" } ] }""",
        "needs the card group 'adaptations'")]
    [InlineData("""{ "id": "T1", "name": "X", "type": "minion", "health": 1, "battlecry": [ { "do": "summonJade" } ] }""",
        "needs the card group 'jadeGolems'")]
    public void BrokenCard_GivesAClearError(string cardJson, string expectedError)
    {
        var error = Assert.Throws<CardDataException>(() => TestCards.With(cardJson));

        Assert.Contains(error.Errors, e => e.Contains(expectedError));
    }

    [Fact]
    public void CardGroups_AreReadFromTheFiles()
    {
        var cards = TestCards.With("""{ "id": "T1", "name": "X", "type": "minion", "health": 1 }""", """ "mine": ["T1", "T_RECRUIT", "T_MISSING"] """);

        Assert.Equal(new[] { "T1", "T_RECRUIT", "T_MISSING" }, cards.Group("mine"));
        Assert.Equal(new[] { "T1", "T_RECRUIT" }, cards.GroupCards("mine").Select(c => c.Id));
        Assert.Empty(cards.Group("other"));
    }

    [Theory]
    [InlineData(""" "mine": [] """, "group 'mine' is empty")]
    [InlineData(""" "mine": "T1" """, "'mine' must be a list of strings")]
    public void BrokenCardGroup_GivesAClearError(string groupsJson, string expectedError)
    {
        var error = Assert.Throws<CardDataException>(() => TestCards.With("""{ "id": "T1", "name": "X", "type": "minion", "health": 1 }""", groupsJson));

        Assert.Contains(error.Errors, e => e.Contains(expectedError));
    }

    [Fact]
    public void DuplicateCardGroup_IsAnError()
    {
        var once = TestCards.With("", """ "mine": ["T_RECRUIT"] """);

        var error = Assert.Throws<CardDataException>(() =>
            once.With(("again.json", """{ "groups": { "mine": ["T_RECRUIT"] }, "cards": [] }""")));
        Assert.Contains(error.Errors, e => e.Contains("duplicate group 'mine'"));
    }

    [Fact]
    public void BuiltInCardGroups_Exist()
    {
        foreach (var group in new[] { CardGroups.Cthun, CardGroups.JadeGolems, CardGroups.Adaptations })
            Assert.NotEmpty(CardDatabase.Default.Group(group));
        Assert.Equal(30, CardDatabase.Default.Group(CardGroups.JadeGolems).Count);
    }

    [Fact]
    public void InvalidJson_IsReported()
    {
        var error = Assert.Throws<CardDataException>(() =>
            CardDatabase.Empty.With(("broken.json", "{ \"cards\": [ ")));

        Assert.Contains("broken.json: invalid JSON", error.Errors[0]);
    }

    [Fact]
    public void AllErrors_AreReportedAtOnce()
    {
        var error = Assert.Throws<CardDataException>(() => TestCards.With("""
            { "id": "T1", "name": "A", "type": "minion" },
            { "id": "T2", "name": "B", "type": "spell", "effects": [ { "do": "fly" } ] }
            """));

        Assert.Equal(2, error.Errors.Count);
    }

    [Fact]
    public void CardsCanBeLoadedFromADirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "brewstone-test-" + Guid.NewGuid());
        Directory.CreateDirectory(Path.Combine(directory, "nested"));
        try
        {
            File.WriteAllText(Path.Combine(directory, "a.json"), """
                { "set": "MINE", "cards": [ { "id": "MY_1", "name": "Mine", "type": "minion", "health": 1,
                  "deathrattle": [ { "do": "summon", "card": "MY_2" } ] } ] }
                """);
            // References work across files.
            File.WriteAllText(Path.Combine(directory, "nested", "b.json"), """
                { "set": "MINE", "cards": [ { "id": "MY_2", "name": "Token", "type": "minion", "health": 1 } ] }
                """);

            var cards = CardDatabase.Default.WithDirectory(directory);

            Assert.Equal("MINE", cards.Get("MY_1").Set);
            Assert.True(cards.TryGet("MY_2", out _));
            Assert.False(CardDatabase.Default.TryGet("MY_1", out _));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
