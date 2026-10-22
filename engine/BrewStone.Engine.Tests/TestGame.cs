using BrewStone.Engine.Cards;
using BrewStone.Engine.Entities;

namespace BrewStone.Engine.Tests;

/// <summary>Cards from the built-in database, by name, for readable tests.</summary>
internal static class TestCards
{
    private static CardDefinition Get(string id) => CardDatabase.Default.Get(id);

    // Core
    public static CardDefinition TheCoin => Get("GAME_005");
    public static CardDefinition Jaina => Get("HERO_08");
    public static CardDefinition Guldan => Get("HERO_07");
    public static CardDefinition Garrosh => Get("HERO_01");
    public static CardDefinition Valeera => Get("HERO_03");
    public static CardDefinition Uther => Get("HERO_04");
    public static CardDefinition Rexxar => Get("HERO_05");
    public static CardDefinition Malfurion => Get("HERO_06");
    public static CardDefinition Anduin => Get("HERO_09");
    public static CardDefinition Thrall => Get("HERO_02");
    public static CardDefinition DamagedGolem => Get("skele21");
    public static CardDefinition HealingTotem => Get("NEW1_009");

    // Basic
    public static CardDefinition Wisp => Get("CS2_231");
    public static CardDefinition MurlocRaider => Get("CS2_168");
    public static CardDefinition StonetuskBoar => Get("CS2_171");
    public static CardDefinition ElvenArcher => Get("CS2_189");
    public static CardDefinition VoodooDoctor => Get("EX1_011");
    public static CardDefinition BloodfenRaptor => Get("CS2_172");
    public static CardDefinition RiverCrocolisk => Get("CS2_120");
    public static CardDefinition FrostwolfGrunt => Get("CS2_121");
    public static CardDefinition KoboldGeomancer => Get("CS2_142");
    public static CardDefinition RaidLeader => Get("CS2_122");
    public static CardDefinition ShatteredSunCleric => Get("EX1_019");
    public static CardDefinition ChillwindYeti => Get("CS2_182");
    public static CardDefinition BoulderfistOgre => Get("CS2_200");
    public static CardDefinition ArcaneMissiles => Get("EX1_277");
    public static CardDefinition ArcaneExplosion => Get("CS2_025");
    public static CardDefinition Frostbolt => Get("CS2_024");
    public static CardDefinition ArcaneIntellect => Get("CS2_023");
    public static CardDefinition Fireball => Get("CS2_029");
    public static CardDefinition WaterElemental => Get("CS2_033");
    public static CardDefinition MortalCoil => Get("EX1_302");
    public static CardDefinition Voidwalker => Get("CS2_065");
    public static CardDefinition Succubus => Get("EX1_306");
    public static CardDefinition Hellfire => Get("CS2_062");
    public static CardDefinition BlessingOfKings => Get("CS2_092");
    public static CardDefinition Assassinate => Get("CS2_076");
    public static CardDefinition ShieldBlock => Get("EX1_606");
    public static CardDefinition ArcaniteReaper => Get("CS2_112");
    public static CardDefinition WickedKnife => Get("CS2_082");

    // Classic
    public static CardDefinition ArgentSquire => Get("EX1_008");
    public static CardDefinition WorgenInfiltrator => Get("EX1_010");
    public static CardDefinition AbusiveSergeant => Get("CS2_188");
    public static CardDefinition ManaWyrm => Get("NEW1_012");
    public static CardDefinition LootHoarder => Get("EX1_096");
    public static CardDefinition KnifeJuggler => Get("NEW1_019");
    public static CardDefinition DireWolfAlpha => Get("EX1_162");
    public static CardDefinition Armorsmith => Get("EX1_402");
    public static CardDefinition AcolyteOfPain => Get("EX1_007");
    public static CardDefinition ThrallmarFarseer => Get("EX1_021");
    public static CardDefinition EmperorCobra => Get("EX1_170");
    public static CardDefinition HarvestGolem => Get("EX1_556");
    public static CardDefinition IronbeakOwl => Get("CS2_203");
    public static CardDefinition CultMaster => Get("EX1_595");

    /// <summary>Built-in cards plus extra test-only cards written in JSON.</summary>
    public static CardDatabase With(string cardsJson) =>
        CardDatabase.Default.With(("test.json", $$"""{ "set": "TEST", "cards": [ {{cardsJson}} ] }"""));
}

/// <summary>
/// Helpers for setting up exact game situations in tests.
/// </summary>
internal static class TestGame
{
    /// <summary>
    /// Creates and starts a game with unshuffled decks (top = first card).
    /// By default both decks are 30 Wisps, P1 is Jaina (Mage), P2 is Gul'dan (Warlock).
    /// </summary>
    public static Game Start(
        IEnumerable<CardDefinition>? firstDeck = null,
        IEnumerable<CardDefinition>? secondDeck = null,
        ulong seed = 1,
        CardDefinition? firstHero = null,
        CardDefinition? secondHero = null,
        CardDatabase? cards = null)
    {
        var game = new Game(new GameSetup
        {
            First = new PlayerSetup
            {
                Name = "P1",
                Hero = firstHero ?? TestCards.Jaina,
                Deck = (firstDeck ?? Wisps(30)).ToList(),
            },
            Second = new PlayerSetup
            {
                Name = "P2",
                Hero = secondHero ?? TestCards.Guldan,
                Deck = (secondDeck ?? Wisps(30)).ToList(),
            },
            Seed = seed,
            ShuffleDecks = false,
            Cards = cards ?? CardDatabase.Default,
        });

        game.Start();
        return game;
    }

    public static IEnumerable<CardDefinition> Wisps(int count) => Enumerable.Repeat(TestCards.Wisp, count);

    public static Player P1(this Game game) => game.Players[0];

    public static Player P2(this Game game) => game.Players[1];

    public static Card Give(this Game game, Player player, CardDefinition definition) =>
        game.AddToHand(player, definition) ?? throw new InvalidOperationException("Hand is full.");

    /// <summary>Puts a minion directly on the board, ready to attack by default.</summary>
    public static Minion PutOnBoard(this Game game, Player player, CardDefinition definition, bool ready = true)
    {
        var minion = game.Summon(player, definition) ?? throw new InvalidOperationException("Board is full.");
        if (ready)
            minion.IsSummoningSick = false;
        game.Settle();
        return minion;
    }

    /// <summary>Gives the player enough mana and plays the card.</summary>
    public static ActionResult Play(this Game game, CardDefinition definition, Character? target = null, int? position = null)
    {
        var player = game.CurrentPlayer;
        player.Mana = Math.Max(player.Mana, definition.Cost);
        var card = game.Give(player, definition);
        return game.PlayCard(card.Id, target?.Id, position);
    }

    public static void SetMana(this Player player, int mana)
    {
        player.MaxMana = mana;
        player.Mana = mana;
    }

    public static void AssertOk(this ActionResult result) => Assert.True(result.Success, result.Error);

    public static void AssertFails(this ActionResult result, string? errorContains = null)
    {
        Assert.False(result.Success);
        if (errorContains is not null)
            Assert.Contains(errorContains, result.Error);
    }
}
