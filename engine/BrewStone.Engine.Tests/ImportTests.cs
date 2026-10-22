using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;

namespace BrewStone.Engine.Tests;

public class ConverterTests
{
    private static ConversionResult Convert() => HearthstoneJsonConverter.Convert(HsJsonSample.English, source: "sample");

    private static CardDatabase LoadSample(out CardDataReport report)
    {
        var (cards, dataReport) = CardDatabase.Default.WithCardData(("sample.json", Convert().Json));
        report = dataReport;
        return cards;
    }

    [Fact]
    public void Convert_SkipsWhatTheEngineCantUse()
    {
        var result = Convert();

        Assert.Equal(14, result.Converted);
        Assert.Equal(1, result.Skipped["enchantment"]);
        Assert.Equal(1, result.Skipped["minion without health/durability"]);
    }

    [Theory]
    [InlineData("[x]<b>Battlecry:</b> Deal $2 damage\nto a minion.", "Battlecry: Deal 2 damage to a minion.")]
    [InlineData("Restore #4 Health.", "Restore 4 Health.")]
    [InlineData("<i>Flavor-like italics</i>", "Flavor-like italics")]
    [InlineData("Получает Рывок, пока [x]у вас в руках есть оружие.", "Получает Рывок, пока у вас в руках есть оружие.")]
    [InlineData("<b>Провокация</b>\nВ конце вашего хода вы берете карту.", "Провокация. В конце вашего хода вы берете карту.")]
    [InlineData("[x]<b>Freeze</b> any character\ndamaged by this minion.", "Freeze any character damaged by this minion.")]
    public void CleanText_RemovesMarkup(string raw, string expected)
    {
        Assert.Equal(expected, HearthstoneJsonConverter.CleanText(raw));
    }

    [Fact]
    public void Convert_MapsFields()
    {
        var cards = LoadSample(out _);

        var raptor = cards.Get("CS2_172");
        Assert.Equal(576, raptor.DbfId);
        Assert.Equal(Race.Beast, raptor.Race);
        Assert.Equal("CORE", raptor.Set);

        var kazakus = cards.Get("CFM_621");
        Assert.Equal(Rarity.Legendary, kazakus.Rarity);
        Assert.True(kazakus.IsUsableBy(CardClass.Priest));
        Assert.False(kazakus.IsUsableBy(CardClass.Rogue));

        var geomancer = cards.Get("CS2_142");
        Assert.Equal(1, geomancer.SpellDamage);

        Assert.Equal(CardClass.Neutral, cards.Get("DREAM_02").Class);
        Assert.Equal("Deal 6 damage.", cards.Get("CS2_029").Text);
    }

    [Fact]
    public void VanillaCards_AreImplementedWithoutBehaviour()
    {
        var cards = LoadSample(out var report);

        var senjin = cards.Get("CS2_179");
        Assert.True(senjin.IsVanilla);
        Assert.True(senjin.IsImplemented);
        Assert.True(senjin.HasKeyword(Keyword.Taunt));
        Assert.Contains(senjin, report.Added);

        Assert.True(cards.Get("EX1_029").IsImplemented);   // Leper Gnome: behaviour from standard2017/neutral.json
        Assert.False(cards.Get("CFM_621").IsImplemented);  // Kazakus: no behaviour yet
        Assert.False(cards.Get("EX1_284").IsImplemented);  // Azure Drake: spell damage AND a battlecry
    }

    [Fact]
    public void LocalizedImport_UsesEnglishToFindVanillaCards()
    {
        var result = HearthstoneJsonConverter.Convert(HsJsonSample.Russian, HsJsonSample.English);
        var (cards, _) = CardDatabase.Default.WithCardData(("ru.json", result.Json));

        Assert.Equal("Щитоносец Сен'джин", cards.Get("CS2_179").Name);
        Assert.True(cards.Get("CS2_179").IsImplemented);
        Assert.Equal("Прокаженный гном", cards.Get("EX1_029").Name);
        Assert.Single(cards.Get("EX1_029").Deathrattle);
        Assert.Equal("Огненный шар", cards.Get("CS2_029").Name);
    }

    [Fact]
    public void Data_OverridesStatsButKeepsBehaviour()
    {
        var cards = LoadSample(out var report);
        var game = TestGame.Start(cards: cards);

        var fireball = cards.Get("CS2_029");
        Assert.Equal(315, fireball.DbfId);
        Assert.Contains(fireball, report.Updated);

        game.Play(fireball, game.P2().Hero).AssertOk();
        Assert.Equal(24, game.P2().Hero.Health);

        // The sample says Mana Wyrm is 1/2: the data wins, and the difference is reported.
        var wyrm = cards.Get("NEW1_012");
        Assert.Equal(2, wyrm.Health);
        Assert.Single(wyrm.Triggers);
        var difference = Assert.Single(report.Differences);
        Assert.Equal(new StatDifference("NEW1_012", "Mana Wyrm", "health", "3", "2"), difference);
    }

    [Fact]
    public void Data_KeepsKeywordsItDoesNotKnow()
    {
        var cards = LoadSample(out _);

        // HearthstoneJSON's FREEZE tag is ambiguous, so Water Elemental keeps ours.
        Assert.True(cards.Get("CS2_033").HasKeyword(Keyword.Freeze));
        Assert.Equal(Race.Elemental, cards.Get("CS2_033").Race);
    }

    [Fact]
    public void Heroes_KeepTheirHeroPower()
    {
        var cards = LoadSample(out _);

        Assert.Equal("CS2_034", cards.Get("HERO_08").HeroPowerId);
        Assert.True(cards.TryGetByDbfId(637, out var jaina));
        Assert.Equal("HERO_08", jaina.Id);
    }

    [Fact]
    public void Tokens_UseTheDataOfTheBuildBeingPlayed()
    {
        var (cards, _) = CardDatabase.Default.WithCardData(("tokens.json", """
            { "cards": [ { "id": "skele21", "name": "Damaged Golem", "type": "minion", "cost": 1,
                           "attack": 5, "health": 5, "collectible": false } ] }
            """));
        var game = TestGame.Start(cards: cards);
        var golem = game.PutOnBoard(game.P1(), cards.Get("EX1_556"));

        game.Play(cards.Get("CS2_029"), golem).AssertOk();

        Assert.Equal(5, game.P1().Board[0].Attack);
    }

    [Fact]
    public void DataFiles_CantContainBehaviour()
    {
        var error = Assert.Throws<CardDataException>(() => CardDatabase.Default.WithCardData(("bad.json", """
            { "cards": [ { "id": "X", "name": "X", "type": "spell", "effects": [ { "do": "draw" } ] } ] }
            """)));

        Assert.Contains(error.Errors, e => e.Contains("'effects' is behaviour"));
    }

    [Fact]
    public void DataTypeMismatch_IsAnError()
    {
        var error = Assert.Throws<CardDataException>(() => CardDatabase.Default.WithCardData(("bad.json", """
            { "cards": [ { "id": "CS2_029", "name": "Fireball", "type": "minion", "health": 1 } ] }
            """)));

        Assert.Contains(error.Errors, e => e.Contains("is a Minion in the data"));
    }

    [Fact]
    public void UnimplementedCards_CantBeUsedInAGame()
    {
        var cards = LoadSample(out _);

        var error = Assert.Throws<ArgumentException>(() =>
            TestGame.Start(firstDeck: new[] { cards.Get("CFM_621") }, cards: cards));

        Assert.Contains("Kazakus", error.Message);
    }
}

public class DeckTests
{
    private static CardDatabase Sample() =>
        CardDatabase.Default.WithCardData(("sample.json", HearthstoneJsonConverter.Convert(HsJsonSample.English).Json)).Database;

    [Fact]
    public void BuiltInFormats_Load()
    {
        var standard = GameFormat.Get("standard-2017-12");

        Assert.Equal("22611", standard.Build);
        Assert.Contains("LOOTAPALOOZA", standard.Sets);
        Assert.Contains("EX1_284", standard.Banned);
        Assert.Contains(GameFormat.BuiltIn, f => f.Id == "wild-2017-12");
    }

    [Fact]
    public void StandardFormat_ExcludesHallOfFame()
    {
        var cards = Sample();
        var standard = GameFormat.Get("standard-2017-12");
        var wild = GameFormat.Get("wild-2017-12");

        Assert.False(standard.Allows(cards.Get("EX1_284")));
        Assert.True(wild.Allows(cards.Get("EX1_284")));
        Assert.True(standard.Allows(cards.Get("CFM_621")));
    }

    [Fact]
    public void StarterDecks_AreLegal()
    {
        var standard = GameFormat.Get("standard-2017-12");

        foreach (var setup in new[] { Cards.Sets.StarterDecks.Mage(), Cards.Sets.StarterDecks.Warlock(), Cards.Sets.StarterDecks.Warrior() })
            Assert.Empty(DeckRules.Validate(setup.Hero, setup.Deck, standard));
    }

    [Fact]
    public void DeckRules_ReportProblems()
    {
        var cards = Sample();
        var deck = Enumerable.Repeat(cards.Get("CS2_029"), 3)          // 3 Fireballs
            .Append(cards.Get("CS2_112"))                               // a Warrior weapon
            .Append(cards.Get("EX1_029"))                               // fine
            .Concat(Enumerable.Repeat(cards.Get("CFM_621"), 2))         // 2 copies of a legendary
            .Concat(Enumerable.Repeat(cards.Get("CS2_179"), 2))
            .ToList();

        var problems = DeckRules.Validate(cards.Get("HERO_08"), deck, GameFormat.Get("standard-2017-12"));

        Assert.Contains(problems, p => p.Contains("needs 30 cards"));
        Assert.Contains(problems, p => p.Contains("Fireball: 3 copies"));
        Assert.Contains(problems, p => p.Contains("Arcanite Reaper is a Warrior card"));
        Assert.Contains(problems, p => p.Contains("Kazakus isn't implemented"));
        Assert.DoesNotContain(problems, p => p.Contains("Leper Gnome"));
        Assert.Contains(problems, p => p.Contains("Kazakus: 2 copies, at most 1"));
        Assert.DoesNotContain(problems, p => p.Contains("Sen'jin"));
    }

    [Fact]
    public void DeathKnightHeroCards_AreDeckable()
    {
        var result = HearthstoneJsonConverter.Convert("""
            [{"id":"ICC_481","dbfId":43398,"name":"Thrall, Deathseer","text":"<b>Battlecry:</b> Transform your minions into random ones that cost (2) more.",
              "cardClass":"SHAMAN","set":"ICECROWN","type":"HERO","rarity":"LEGENDARY","cost":5,"health":30,"armor":5,
              "collectible":true,"mechanics":["BATTLECRY"]}]
            """);
        var (cards, _) = CardDatabase.Default.WithCardData(("dk.json", result.Json));

        Assert.True(DeckRules.IsDeckable(cards.Get("ICC_481")));
        Assert.Equal(5, cards.Get("ICC_481").Cost);
    }

    [Fact]
    public void StartingHeroes_AreNotDeckable()
    {
        var cards = Sample();

        Assert.False(DeckRules.IsDeckable(cards.Get("HERO_08")));
        Assert.True(DeckRules.IsDeckable(cards.Get("CS2_029")));
    }

    [Fact]
    public void DeckCode_RoundTrips()
    {
        var deck = new DeckList(DeckList.FormatStandard, new[] { 637 },
            new[] { (315, 2), (576, 1), (1311, 2), (99999, 3) });

        var code = DeckCode.Encode(deck);
        var decoded = DeckCode.Decode(code);

        Assert.Equal(deck.Format, decoded.Format);
        Assert.Equal(deck.HeroDbfIds, decoded.HeroDbfIds);
        Assert.Equal(deck.Cards.OrderBy(c => c.DbfId), decoded.Cards.OrderBy(c => c.DbfId));
    }

    [Fact]
    public void DeckCode_AcceptsAPastedDeckList()
    {
        var code = DeckCode.Encode(new DeckList(DeckList.FormatStandard, new[] { 637 }, new[] { (315, 2) }));
        var pasted = $"### Fireball Mage\n# Class: Mage\n# Format: Standard\n#\n{code}\n# To use this deck, copy it to your clipboard";

        Assert.Equal(new[] { (315, 2) }, DeckCode.Decode(pasted).Cards);
    }

    [Fact]
    public void DeckCode_BecomesAPlayerSetup()
    {
        var cards = Sample();
        // Medivh is an alternative Mage hero without a hero power of its own: Jaina is used.
        var code = DeckCode.Encode(new DeckList(DeckList.FormatStandard, new[] { 2829 },
            new[] { (315, 2), (1311, 2), (576, 2) }));

        var setup = DeckCode.ToPlayerSetup(code, cards, "P1");

        Assert.Equal("HERO_08", setup.Hero.Id);
        Assert.Equal(6, setup.Deck.Count);
        Assert.Equal(2, setup.Deck.Count(c => c.Id == "CS2_179"));
    }

    [Fact]
    public void DeckCode_WithUnknownCards_ExplainsWhatToDo()
    {
        var code = DeckCode.Encode(new DeckList(DeckList.FormatStandard, new[] { 637 }, new[] { (123456, 2) }));

        var error = Assert.Throws<ArgumentException>(() => DeckCode.ToPlayerSetup(code, CardDatabase.Default, "P1"));

        Assert.Contains("Import card data", error.Message);
    }

    [Fact]
    public void BrokenDeckCode_IsRejected()
    {
        Assert.Throws<FormatException>(() => DeckCode.Decode("definitely not a deck code!"));
        Assert.Throws<FormatException>(() => DeckCode.Decode("AAEB"));
    }
}
