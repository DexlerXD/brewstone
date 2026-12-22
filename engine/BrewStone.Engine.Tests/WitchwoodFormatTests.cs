using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Effects;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;

namespace BrewStone.Engine.Tests;

public class WitchwoodFormatTests
{
    private static GameFormat Format => GameFormat.Get("standard-witchwood-release");

    [Fact]
    public void Release_is_available_in_the_catalog_without_changing_the_default()
    {
        Assert.Equal("11.0.0.23966", Format.Patch);
        Assert.Equal("23966", Format.Build);
        Assert.Equal("2018-04-10", Format.Date); // Client patch, not expansion opening day.
        Assert.Equal(new Version(11, 0, 0, 23966), Format.Rules.Patch);
        Assert.False(Format.Rules.AbilityDamageBreaksStealth);
        Assert.True(Format.Rules.AfterSpellTriggersOnCounteredSpell); // Before 11.2.
        Assert.False(Format.IsInDevelopment);
        Assert.DoesNotContain(GameFormat.InDevelopment, f => f.Id == Format.Id);
        Assert.Contains(GameFormat.BuiltIn, f => f.Id == Format.Id);
        Assert.Equal(new[] { "standard-2017-12", "standard-2018-03", "standard-witchwood-release", "standard-witchwood-final", "standard-boomsday-release", "standard-boomsday-final",
            "standard-rastakhan-release", "standard-rastakhan-final", "wild-2017-12" },
            GameFormat.BuiltIn.Select(f => f.Id));
        Assert.Equal("standard-2017-12", GameFormat.Default.Id);
    }

    [Fact]
    public void Development_snapshot_cannot_be_the_default()
    {
        var error = Assert.Throws<FormatException>(() => GameFormat.Parse("""
            { "id": "unfinished", "name": "Unfinished", "patch": "11.0.0.23966",
              "isInDevelopment": true, "isDefault": true }
            """));
        Assert.Contains("can't be the default", error.Message);
    }

    [Fact]
    public void Rotation_checks_decks_without_changing_the_previous_standard()
    {
        Assert.Equal(new[] { "CORE", "EXPERT1", "UNGORO", "ICECROWN", "LOOTAPALOOZA", "GILNEAS" }, Format.Sets);
        var previous = GameFormat.Get("standard-2018-03");
        var deck = Enumerable.Range(0, 15).SelectMany(i => Enumerable.Repeat(new CardDefinition
        {
            Id = $"W_BASE_{i}", Name = $"Base {i}", Type = CardType.Minion,
            Set = "CORE", Cost = 1, Attack = 1, Health = 1,
        }, 2)).ToList();
        Assert.Empty(DeckRules.Validate(TestCards.MageHero, deck, Format));

        foreach (var set in new[] { "OG", "KARA", "GANGS", "GILNEAS", "BOOMSDAY", "TROLL" })
        {
            var changed = deck.ToList();
            changed[0] = changed[0] with { Id = "W_CHANGED", Set = set };
            var errors = DeckRules.Validate(TestCards.MageHero, changed, Format);
            if (set == "GILNEAS")
                Assert.Empty(errors);
            else
                Assert.Contains(errors, e => e.Contains("not allowed"));
            Assert.Equal(set is "OG" or "KARA" or "GANGS", previous.Allows(changed[0]));
        }
    }

    [Fact]
    public void Hall_of_fame_ids_are_banned_even_if_the_source_calls_them_classic()
    {
        var inherited = GameFormat.Get("standard-2018-03").Banned;
        Assert.Equal(inherited.Concat(new[] { "EX1_050", "EX1_295", "EX1_620" }), Format.Banned);
        foreach (var id in Format.Banned)
            Assert.False(Format.Allows(new CardDefinition { Id = id, Name = id, Type = CardType.Minion, Set = "EXPERT1" }));
    }

    // Minimal 23966-shaped rows: in this build the three 2018 Hall of Fame cards
    // have no set. This exercises conversion AND merging, not a repaired fixture.
    private const string Raw = """
        [
          { "id": "EX1_050", "name": "Coldlight Oracle", "type": "MINION", "cost": 3, "attack": 2, "health": 2, "collectible": true },
          { "id": "EX1_295", "name": "Ice Block", "type": "SPELL", "cost": 3, "collectible": true },
          { "id": "EX1_620", "name": "Molten Giant", "type": "MINION", "cost": 20, "attack": 8, "health": 8, "collectible": true },
          { "id": "GIL_809", "name": "Unpowered Steambot", "type": "MINION", "set": "GILNEAS", "cost": 4, "attack": 0, "health": 9, "mechanics": ["TAUNT"], "text": "Taunt", "collectible": true },
          { "id": "GIL_207", "name": "Phantom Militia", "type": "MINION", "set": "GILNEAS", "cost": 3, "attack": 2, "health": 4, "mechanics": ["ECHO", "TAUNT"], "text": "Echo. Taunt", "collectible": true },
          { "id": "W_RUSH", "name": "Rush fixture", "type": "MINION", "set": "GILNEAS", "cost": 1, "attack": 1, "health": 1, "mechanics": ["RUSH"], "text": "Rush", "collectible": true },
          { "id": "W_START", "name": "Start fixture", "type": "MINION", "set": "GILNEAS", "cost": 1, "attack": 1, "health": 1, "mechanics": ["START_OF_GAME"], "text": "Start of Game: Upgrade your Hero Power.", "collectible": true }
        ]
        """;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Import_preserves_missing_sets_and_distinguishes_supported_and_unsupported_mechanics(bool localized)
    {
        var raw = localized ? Raw.Replace("Taunt", "Провокация").Replace("Echo", "Эхо").Replace("Rush", "Натиск") : Raw;
        var converted = HearthstoneJsonConverter.Convert(raw, localized ? Raw : null, build: "23966");
        var cards = CardDatabase.ForFormat(Format).WithCardData(("23966.json", converted.Json)).Database;
        Assert.Equal("23966", cards.DataBuild);
        foreach (var id in new[] { "EX1_050", "EX1_295", "EX1_620" })
        {
            Assert.Equal("", cards.Get(id).Set);
            Assert.False(Format.Allows(cards.Get(id)));
        }
        Assert.True(cards.Get("GIL_809").IsImplemented);
        Assert.True(cards.Get("GIL_809").HasKeyword(Keyword.Taunt));
        Assert.True(cards.Get("GIL_207").IsImplemented);
        Assert.True(cards.Get("GIL_207").HasKeyword(Keyword.Echo));
        Assert.True(cards.Get("W_RUSH").IsImplemented);
        Assert.True(cards.Get("W_RUSH").HasKeyword(Keyword.Rush));
        foreach (var id in new[] { "W_START" })
        {
            Assert.False(cards.Get(id).IsImplemented);
            Assert.False(cards.Get(id).IsVanilla);
            Assert.Contains(DeckRules.Validate(TestCards.MageHero, new[] { cards.Get(id) }, Format),
                e => e.Contains("isn't implemented"));
        }
    }

    [Fact]
    public void Random_pools_rotate_but_explicit_summons_can_still_use_old_tokens()
    {
        const string fixture = """
            { "cards": [
              { "id": "W_NEW", "name": "New", "type": "minion", "set": "GILNEAS", "cost": 19, "attack": 1, "health": 1 },
              { "id": "W_OLD", "name": "Old", "type": "minion", "set": "OG", "cost": 19, "attack": 1, "health": 1 },
              { "id": "W_TOKEN", "name": "Old token", "type": "minion", "set": "OG", "cost": 19, "attack": 2, "health": 3, "collectible": false },
              { "id": "W_CALL", "name": "Call", "type": "spell", "cost": 0, "collectible": false,
                "effects": [ { "do": "summon", "card": "W_TOKEN" }, { "do": "addRandomToHand", "where": { "type": "minion", "cost": 19 } } ] }
            ] }
            """;
        foreach (var format in new[] { GameFormat.Get("standard-2018-03"), Format })
        {
            var cards = TestCards.On(CardDatabase.ForFormat(format)).With(("pool.json", fixture));
            var game = TestGame.Start(cards: cards, format: format, firstDeck: Array.Empty<CardDefinition>());
            var expected = format.Id == Format.Id ? "W_NEW" : "W_OLD";
            Assert.Equal(expected, Assert.Single(game.RandomCardPool(new Filter { Type = CardType.Minion, Cost = 19 })).Id);
            game.Play(cards.Get("W_CALL")).AssertOk();
            Assert.Equal(expected, Assert.Single(game.P1().Hand).Definition.Id);
            var token = Assert.Single(game.P1().Board);
            Assert.Equal("W_TOKEN", token.Definition.Id);
            Assert.Equal(2, token.Attack);
            Assert.Equal(3, token.Health);
        }
    }
}
