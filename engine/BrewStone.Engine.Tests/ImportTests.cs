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

        Assert.Equal(15, result.Converted);
        Assert.Equal(1, result.Skipped["enchantment"]);
        Assert.Equal(1, result.Skipped["minion without health/durability"]);
    }

    [Theory]
    [InlineData("[x]<b>Battlecry:</b> Deal $2 damage\nto a minion.", "Battlecry: Deal 2 damage to a minion.")]
    [InlineData("Restore #4 Health.", "Restore 4 Health.")]
    [InlineData("<i>Flavor-like italics</i>", "Flavor-like italics")]
    [InlineData("Атакует, пока [x]светит солнце.", "Атакует, пока светит солнце.")]
    [InlineData("<b>Провокация</b>\nВ конце хода берет карту.", "Провокация. В конце хода берет карту.")]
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
        Assert.Equal("Sample Blast", cards.Get("CS2_029").Name);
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

        Assert.True(cards.Get("EX1_029").IsImplemented);   // has a deathrattle, and we have behaviour for it
        // A battlecry with behaviour, but its tokens (the potion options) aren't in this sample.
        Assert.False(cards.Get("CFM_621").IsImplemented);
        Assert.Contains(report.Broken, b => b.Card.Id == "CFM_621" && b.Error.Contains("unknown card 'CFM_621t11'"));
        Assert.False(cards.Get("EX1_560").IsImplemented);  // text we have no behaviour for
        Assert.False(cards.Get("EX1_284").IsImplemented);  // spell damage AND a battlecry: not vanilla
    }

    [Theory]
    [InlineData("MODULAR")]
    [InlineData("MAGNETIC")]
    public void Convert_ImportsMagneticAndKeepsExtraEffectsSubjectToCoverage(string mechanic)
    {
        var data = HearthstoneJsonConverter.Convert($$"""
            [
              { "id": "T_FITTING", "name": "Fitting", "set": "TEST", "type": "MINION", "cost": 2, "attack": 2, "health": 3,
                "race": "MECHANICAL", "collectible": true, "mechanics": ["{{mechanic}}"], "text": "<b>Magnetic</b>" },
              { "id": "T_REINFORCEMENT", "name": "Reinforcement", "set": "TEST", "type": "MINION", "cost": 3, "attack": 2, "health": 3,
                "race": "MECHANICAL", "collectible": true, "mechanics": ["{{mechanic}}", "BATTLECRY"],
                "text": "<b>Magnetic</b>. <b>Battlecry:</b> Gain 2 Armor." }
            ]
            """);
        var (imported, _) = CardDatabase.Empty.WithCardData(("sample.json", data.Json));
        Assert.True(imported.Get("T_FITTING").IsImplemented);
        Assert.True(imported.Get("T_FITTING").HasKeyword(Keyword.Magnetic));
        Assert.False(imported.Get("T_REINFORCEMENT").IsImplemented);

        var definitions = CardDatabase.Empty.With(("behaviour.json", """
            { "set": "TEST", "behaviourOnly": true, "cards": [
              { "id": "T_REINFORCEMENT", "type": "minion", "battlecry": [ { "do": "gainArmor", "amount": 2 } ] }
            ] }
            """));
        var (merged, _) = definitions.WithCardData(("sample.json", data.Json));
        var withBehaviour = merged.Get("T_REINFORCEMENT");
        Assert.True(withBehaviour.IsImplemented);
        Assert.True(withBehaviour.HasKeyword(Keyword.Magnetic));
        Assert.Single(withBehaviour.OnPlay);
    }

    [Fact]
    public void LocalizedImport_UsesEnglishToFindVanillaCards()
    {
        var result = HearthstoneJsonConverter.Convert(HsJsonSample.Russian, HsJsonSample.English);
        var (cards, _) = CardDatabase.Default.WithCardData(("ru.json", result.Json));

        Assert.Equal("Пример стены", cards.Get("CS2_179").Name);
        Assert.True(cards.Get("CS2_179").IsImplemented);
        Assert.Equal("Пример гнома", cards.Get("EX1_029").Name);
        Assert.Single(cards.Get("EX1_029").Deathrattle);
        Assert.Equal("Наносит 6 урона.", cards.Get("CS2_029").Text);
    }

    [Fact]
    public void Data_GivesBehaviourItsStats()
    {
        var cards = TestCards.On(LoadSample(out var report));
        var game = TestGame.Start(cards: cards);

        var blast = cards.Get("CS2_029");
        Assert.Equal(315, blast.DbfId);
        Assert.Equal(4, blast.Cost);
        Assert.Contains(blast, report.Updated);
        Assert.Empty(report.Differences); // behaviour files have no stats to disagree with

        game.Play(blast, game.P2().Hero).AssertOk();
        Assert.Equal(24, game.P2().Hero.Health);

        var wyrm = cards.Get("NEW1_012");
        Assert.Equal(3, wyrm.Health);
        Assert.Single(wyrm.Triggers);
    }

    [Fact]
    public void Data_OverridesFullCards_AndReportsDifferences()
    {
        var (cards, report) = TestCards.Database.WithCardData(("data.json", """
            { "cards": [ { "id": "T_BRUTE", "name": "Brute v2", "type": "minion", "cost": 4, "attack": 4, "health": 6 } ] }
            """));

        Assert.Equal(6, cards.Get("T_BRUTE").Health);
        Assert.Equal(new StatDifference("T_BRUTE", "Brute v2", "health", "5", "6"), Assert.Single(report.Differences));
    }

    [Fact]
    public void Data_KeepsKeywordsItDoesNotKnow()
    {
        var cards = LoadSample(out _);

        // HearthstoneJSON's FREEZE tag is ambiguous, so the card keeps the keyword from our behaviour.
        Assert.True(cards.Get("CS2_033").HasKeyword(Keyword.Freeze));
        Assert.Equal(Race.Elemental, cards.Get("CS2_033").Race);
    }

    [Fact]
    public void Heroes_KeepTheirHeroPower()
    {
        var cards = LoadSample(out _);

        Assert.Equal("CS2_034", cards.Get("HERO_08").HeroPowerId);
        Assert.True(cards.TryGetByDbfId(637, out var hero));
        Assert.Equal("HERO_08", hero.Id);
    }

    [Fact]
    public void Tokens_UseTheDataOfTheBuildBeingPlayed()
    {
        var (data, _) = CardDatabase.Default.WithCardData(("tokens.json", """
            { "cards": [
              { "id": "EX1_556", "name": "Golem", "type": "minion", "cost": 3, "attack": 2, "health": 3 },
              { "id": "skele21", "name": "Golem Token", "type": "minion", "cost": 1, "attack": 5, "health": 5, "collectible": false }
            ] }
            """));
        var cards = TestCards.On(data);
        var game = TestGame.Start(cards: cards);
        var golem = game.PutOnBoard(game.P1(), cards.Get("EX1_556"));

        game.Play(TestCards.Blaze, golem).AssertOk();

        Assert.Equal(5, game.P1().Board[0].Attack);
    }

    [Fact]
    public void BuiltInBehaviour_WithATokenMissingFromTheData_OnlyDisablesThatCard()
    {
        // EX1_556's deathrattle summons skele21, which this data doesn't have.
        var (cards, report) = CardDatabase.Default.WithCardData(("tokens.json", """
            { "cards": [
              { "id": "EX1_556", "name": "Golem", "type": "minion", "cost": 3, "attack": 2, "health": 3 },
              { "id": "CS2_029", "name": "Sample", "type": "spell", "cost": 4 }
            ] }
            """));

        var broken = Assert.Single(report.Broken);
        Assert.Equal("EX1_556", broken.Card.Id);
        Assert.Contains("skele21", broken.Error);
        Assert.False(cards.Get("EX1_556").IsImplemented);
        Assert.True(DeckRules.IsDeckable(broken.Card));
        Assert.DoesNotContain(report.WithoutData, c => c.Id == broken.Card.Id);
        Assert.True(cards.Get("CS2_029").IsImplemented);
    }

    [Fact]
    public void BehaviourOnlyToken_RequiresImportedStatsToSatisfyAnEffectReference()
    {
        var definitions = CardDatabase.Empty.With(("behaviour.json", """
            { "set": "TEST", "behaviourOnly": true, "cards": [
              { "id": "T_PARENT", "type": "minion", "deathrattle": [ { "do": "summon", "card": "T_TOKEN" } ] },
              { "id": "T_TOKEN", "type": "minion" }
            ] }
            """));
        var (cards, report) = definitions.WithCardData(("data.json", """
            { "cards": [ { "id": "T_PARENT", "name": "Parent", "type": "minion", "attack": 1, "health": 1 } ] }
            """));

        Assert.False(cards.Get("T_PARENT").IsImplemented);
        Assert.Equal("T_PARENT", Assert.Single(report.Broken).Card.Id);
        Assert.Contains("'T_TOKEN' has no card data", report.Broken[0].Error);
        Assert.Equal("T_TOKEN", Assert.Single(report.WithoutData).Id);

        var (completed, completedReport) = cards.WithCardData(("token-data.json", """
            { "cards": [ { "id": "T_TOKEN", "name": "Token", "type": "minion", "attack": 1, "health": 1, "collectible": false } ] }
            """));

        Assert.True(completed.Get("T_PARENT").IsImplemented);
        Assert.False(cards.Get("T_PARENT").IsImplemented);
        Assert.Empty(completedReport.Broken);
        Assert.Empty(completedReport.WithoutData);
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
            { "cards": [ { "id": "CS2_029", "name": "Sample", "type": "minion", "health": 1 } ] }
            """)));

        Assert.Contains(error.Errors, e => e.Contains("is a Minion in the data"));
    }

    [Fact]
    public void UnimplementedCards_CantBeUsedInAGame()
    {
        var cards = TestCards.On(LoadSample(out _));

        var error = Assert.Throws<ArgumentException>(() =>
            TestGame.Start(firstDeck: new[] { cards.Get("EX1_560") }, cards: cards));

        Assert.Contains("Sample Timekeeper", error.Message);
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
        Assert.Equal(standard, GameFormat.Default);
    }

    [Fact]
    public void BuiltInFormats_ArePlayedByTheirPatchsRules()
    {
        foreach (var format in GameFormat.BuiltIn)
            Assert.Equal(RuleSet.ParsePatch(format.Patch), format.Rules.Patch);
    }

    [Theory]
    [InlineData("9.2.0.21517", "9.2: \"after\" triggers")]
    [InlineData("13.0.0.27845", "13.0: damage redirection chains")]
    [InlineData("22.0", "22.0: enchantment priority")]
    public void FormatsOfOtherPatches_NameTheRuleChangesNotModelled(string patch, string missing)
    {
        var format = GameFormat.Parse($$"""{ "id": "x", "name": "X", "patch": "{{patch}}" }""");

        var error = Assert.Throws<NotSupportedException>(() => format.Rules);
        Assert.Contains(missing, error.Message);
    }

    [Theory]
    [InlineData("""{ "id": "x", "name": "X" }""", "required properties, including the following: Patch")]
    [InlineData("""{ "id": "x", "name": "X", "patch": "ten" }""", "not a patch version")]
    [InlineData("""{ "id": "x", "name": "X", "patch": "10.0.0.22611", "build": "20457" }""", "doesn't match patch")]
    public void BrokenFormat_GivesAClearError(string json, string expected)
    {
        var error = Assert.Throws<FormatException>(() => GameFormat.Parse(json));
        Assert.Contains(expected, error.Message);
    }

    [Fact]
    public void GameRules_ComeFromTheFormat()
    {
        var game = TestGame.Start(format: GameFormat.Get("standard-2017-12"));

        Assert.Equal(new Version(10, 0, 0, 22611), game.Rules.Patch);
        Assert.True(game.Rules.AfterSpellTriggersOnCounteredSpell);
        Assert.True(game.Rules.YoggStopsWhenGone);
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
    public void TestDecks_AreLegal()
    {
        foreach (var setup in new[] { TestDecks.Mage(), TestDecks.Warlock(), TestDecks.Warrior() })
            Assert.Empty(DeckRules.Validate(setup.Hero, setup.Deck));
    }

    [Fact]
    public void DeckRules_ReportProblems()
    {
        var cards = Sample();
        var deck = Enumerable.Repeat(cards.Get("CS2_029"), 3)          // 3 copies
            .Append(cards.Get("CS2_112"))                               // a Warrior weapon
            .Append(cards.Get("EX1_029"))                               // fine
            .Concat(Enumerable.Repeat(cards.Get("EX1_560"), 2))         // 2 copies of an unimplemented legendary
            .Concat(Enumerable.Repeat(cards.Get("CS2_179"), 2))
            .ToList();

        var problems = DeckRules.Validate(cards.Get("HERO_08"), deck, GameFormat.Get("standard-2017-12"));

        Assert.Contains(problems, p => p.Contains("needs 30 cards"));
        Assert.Contains(problems, p => p.Contains("Sample Blast: 3 copies"));
        Assert.Contains(problems, p => p.Contains("Sample Axe is a Warrior card"));
        Assert.Contains(problems, p => p.Contains("Sample Timekeeper isn't implemented"));
        Assert.DoesNotContain(problems, p => p.Contains("Sample Gnome"));
        Assert.Contains(problems, p => p.Contains("Sample Timekeeper: 2 copies, at most 1"));
        Assert.DoesNotContain(problems, p => p.Contains("Sample Wall"));
    }

    [Fact]
    public void DeathKnightHeroCards_AreDeckable()
    {
        var result = HearthstoneJsonConverter.Convert("""
            [{"id":"ICC_481","dbfId":43398,"name":"Sample Death Knight","text":"<b>Battlecry:</b> Do something.",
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
        var pasted = $"### Sample Mage\n# Class: Mage\n# Format: Standard\n#\n{code}\n# To use this deck, copy it to your clipboard";

        Assert.Equal(new[] { (315, 2) }, DeckCode.Decode(pasted).Cards);
    }

    [Fact]
    public void DeckCode_BecomesAPlayerSetup()
    {
        var cards = Sample();
        // HERO_08a is an alternative Mage portrait without a hero power of its own: the basic Mage hero is used.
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
    public void DeckCode_FromTodaysGame_UsesThe2017Cards()
    {
        var cards = Sample();
        // Today's ids: a Mage hero portrait, Core Fireball (69501) and Core Loot Hoarder (69821).
        var code = DeckCode.Encode(new DeckList(DeckList.FormatWild, new[] { 57765 },
            new[] { (69501, 2), (69821, 1), (1311, 2) }));

        var import = DeckImport.Read(code, cards, "P1");

        Assert.Equal("HERO_08", import.Setup.Hero.Id);
        Assert.True(import.HeroSkinReplaced);
        Assert.Equal(3, import.Remapped);
        Assert.Equal(2, import.Setup.Deck.Count(c => c.Id == "CS2_029"));
        Assert.Contains(import.Setup.Deck, c => c.Id == "EX1_029");
        Assert.Equal(new[] { (315, 2), (658, 1), (1311, 2) }.OrderBy(c => c.Item1),
            DeckCode.Decode(import.Code).Cards.OrderBy(c => c.DbfId));
    }

    [Fact]
    public void DeckCode_WithoutPaddingOrWithSpaces_StillReads()
    {
        var code = DeckCode.Encode(new DeckList(DeckList.FormatStandard, new[] { 637 }, new[] { (315, 2), (576, 1) }));

        Assert.Equal(2, DeckCode.Decode(code.TrimEnd('=')).Cards.Count);
        Assert.Equal(2, DeckCode.Decode(" " + code[..10] + " " + code[10..] + " ").Cards.Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void DamagedDeckCode_IsRepaired(int damage)
    {
        var cards = Sample();
        var deck = new DeckList(DeckList.FormatStandard, new[] { 637 }, new[] { (315, 2), (576, 2), (1311, 26) });
        var code = DeckCode.Encode(deck);

        // Misread look-alike letters, like from a photo: swap the case of letters inside the card list.
        var chars = code.ToCharArray();
        var changed = 0;
        for (var i = 12; i < chars.Length && changed < damage; i += 3)
        {
            if (!char.IsLetter(chars[i]))
                continue;
            chars[i] = char.IsUpper(chars[i]) ? char.ToLowerInvariant(chars[i]) : char.ToUpperInvariant(chars[i]);
            changed++;
        }

        var damaged = new string(chars);
        Assert.NotEqual(code, damaged);

        var import = DeckImport.Read(damaged, cards, "P1");

        Assert.Equal(30, import.Setup.Deck.Count);
        Assert.Equal(code.TrimEnd('='), import.RepairedCode);
        Assert.Equal(damage, import.RepairedCharacters);
    }

    [Fact]
    public void HopelessDeckCode_IsRejected()
    {
        Assert.Throws<FormatException>(() => DeckImport.Read("AAECAZ8F/////////////////////////////w", Sample(), "P1"));
    }

    [Fact]
    public void BrokenDeckCode_IsRejected()
    {
        Assert.Throws<FormatException>(() => DeckCode.Decode("definitely not a deck code!"));
        Assert.Throws<FormatException>(() => DeckCode.Decode("AAEB"));
    }
}
