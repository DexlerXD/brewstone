using BrewStone.Engine.Cards;

namespace BrewStone.Engine.Tests;

/// <summary>
/// Made-up cards for tests: they cover the same mechanics as Hearthstone's Basic and
/// Classic cards, but with our own names and ids, so tests don't depend on imported data.
/// (The four totems keep their Hearthstone ids because the Totemic Call script uses them; see TotemsJson.)
/// </summary>
internal static class TestCards
{
    public const string CoinId = "T_COIN";

    public const string Json = """
        // Test cards: complete cards (data + behaviour), made-up names.
        {
          "set": "TEST",
          "cards": [
            { "id": "T_COIN", "name": "Coin", "type": "spell", "cost": 0, "collectible": false,
              "effects": [ { "do": "gainMana", "amount": 1 } ] },

            // Heroes and hero powers
            { "id": "T_HERO_WARRIOR", "name": "Warlord", "type": "hero", "class": "warrior", "health": 30, "heroPower": "T_HP_ARMOR", "collectible": false },
            { "id": "T_HERO_SHAMAN", "name": "Stormcaller", "type": "hero", "class": "shaman", "health": 30, "heroPower": "T_HP_TOTEM", "collectible": false },
            { "id": "T_HERO_ROGUE", "name": "Cutthroat", "type": "hero", "class": "rogue", "health": 30, "heroPower": "T_HP_DAGGER", "collectible": false },
            { "id": "T_HERO_PALADIN", "name": "Crusader", "type": "hero", "class": "paladin", "health": 30, "heroPower": "T_HP_RECRUIT", "collectible": false },
            { "id": "T_HERO_HUNTER", "name": "Ranger", "type": "hero", "class": "hunter", "health": 30, "heroPower": "T_HP_SHOT", "collectible": false },
            { "id": "T_HERO_DRUID", "name": "Wildkeeper", "type": "hero", "class": "druid", "health": 30, "heroPower": "T_HP_CLAWS", "collectible": false },
            { "id": "T_HERO_WARLOCK", "name": "Occultist", "type": "hero", "class": "warlock", "health": 30, "heroPower": "T_HP_PACT", "collectible": false },
            { "id": "T_HERO_MAGE", "name": "Spellweaver", "type": "hero", "class": "mage", "health": 30, "heroPower": "T_HP_PING", "collectible": false },
            { "id": "T_HERO_PRIEST", "name": "Oracle", "type": "hero", "class": "priest", "health": 30, "heroPower": "T_HP_MEND", "collectible": false },

            { "id": "T_HP_ARMOR", "name": "Brace", "type": "heroPower", "cost": 2, "collectible": false,
              "effects": [ { "do": "gainArmor", "amount": 2 } ] },
            { "id": "T_HP_TOTEM", "name": "Call Totem", "type": "heroPower", "cost": 2, "collectible": false,
              "effects": [ { "do": "script", "name": "totemicCall" } ] },
            { "id": "T_HP_DAGGER", "name": "Draw Blade", "type": "heroPower", "cost": 2, "collectible": false,
              "effects": [ { "do": "equipWeapon", "card": "T_DAGGER" } ] },
            { "id": "T_HP_RECRUIT", "name": "Muster", "type": "heroPower", "cost": 2, "collectible": false,
              "effects": [ { "do": "summon", "card": "T_RECRUIT" } ] },
            { "id": "T_HP_SHOT", "name": "Aimed Shot", "type": "heroPower", "cost": 2, "collectible": false,
              "effects": [ { "do": "damage", "amount": 2, "to": "enemyHero" } ] },
            { "id": "T_HP_CLAWS", "name": "Claws", "type": "heroPower", "cost": 2, "collectible": false,
              "effects": [ { "do": "buff", "attack": 1, "thisTurn": true, "to": "friendlyHero" }, { "do": "gainArmor", "amount": 1 } ] },
            { "id": "T_HP_PACT", "name": "Blood Pact", "type": "heroPower", "cost": 2, "collectible": false,
              "effects": [ { "do": "draw" }, { "do": "damage", "amount": 2, "to": "friendlyHero" } ] },
            { "id": "T_HP_PING", "name": "Ping", "type": "heroPower", "cost": 2, "collectible": false, "target": "anyCharacter",
              "effects": [ { "do": "damage", "amount": 1, "to": "target" } ] },
            { "id": "T_HP_MEND", "name": "Mend", "type": "heroPower", "cost": 2, "collectible": false, "target": "anyCharacter",
              "effects": [ { "do": "heal", "amount": 2, "to": "target" } ] },

            // Tokens
            { "id": "T_DAGGER", "name": "Dagger", "type": "weapon", "cost": 1, "attack": 1, "durability": 2, "collectible": false },
            { "id": "T_RECRUIT", "name": "Recruit", "type": "minion", "cost": 1, "attack": 1, "health": 1, "collectible": false },
            { "id": "T_BROKEN_GOLEM", "name": "Broken Golem", "type": "minion", "cost": 1, "attack": 2, "health": 1, "collectible": false },

            // Minions
            { "id": "T_MOTE", "name": "Mote", "type": "minion", "cost": 0, "attack": 1, "health": 1 },
            { "id": "T_FOOTMAN", "name": "Footman", "type": "minion", "cost": 1, "attack": 2, "health": 1 },
            { "id": "T_CHARGER", "name": "Charger", "type": "minion", "cost": 1, "attack": 1, "health": 1, "keywords": ["charge"] },
            { "id": "T_ARCHER", "name": "Archer", "type": "minion", "cost": 1, "attack": 1, "health": 1, "target": "anyCharacter",
              "battlecry": [ { "do": "damage", "amount": 1, "to": "target" } ] },
            { "id": "T_MEDIC", "name": "Medic", "type": "minion", "cost": 1, "attack": 2, "health": 1, "target": "anyCharacter",
              "battlecry": [ { "do": "heal", "amount": 2, "to": "target" } ] },
            { "id": "T_NOVICE", "name": "Novice", "type": "minion", "cost": 1, "attack": 1, "health": 1, "keywords": ["divineShield"] },
            { "id": "T_PROWLER", "name": "Prowler", "type": "minion", "cost": 1, "attack": 2, "health": 1, "keywords": ["stealth"] },
            { "id": "T_TASKMASTER", "name": "Taskmaster", "type": "minion", "cost": 1, "attack": 1, "health": 1, "target": "anyMinion",
              "battlecry": [ { "do": "buff", "attack": 2, "thisTurn": true, "to": "target" } ] },
            { "id": "T_SPELL_EATER", "name": "Spell Eater", "type": "minion", "class": "mage", "cost": 1, "attack": 1, "health": 3,
              "triggers": [ { "on": "spellCast", "effects": [ { "do": "buff", "attack": 1, "to": "self" } ] } ] },
            { "id": "T_SHADE", "name": "Shade", "type": "minion", "class": "warlock", "cost": 1, "attack": 1, "health": 3, "keywords": ["taunt"] },
            { "id": "T_BRAWLER", "name": "Brawler", "type": "minion", "cost": 2, "attack": 3, "health": 2 },
            { "id": "T_TURTLE", "name": "Turtle", "type": "minion", "cost": 2, "attack": 2, "health": 3 },
            { "id": "T_GUARD", "name": "Guard", "type": "minion", "cost": 2, "attack": 2, "health": 2, "keywords": ["taunt"] },
            { "id": "T_APPRENTICE", "name": "Apprentice", "type": "minion", "cost": 2, "attack": 2, "health": 2, "spellDamage": 1 },
            { "id": "T_FIEND", "name": "Fiend", "type": "minion", "class": "warlock", "cost": 2, "attack": 4, "health": 3,
              "battlecry": [ { "do": "discard" } ] },
            { "id": "T_SCAVENGER", "name": "Scavenger", "type": "minion", "cost": 2, "attack": 2, "health": 1,
              "deathrattle": [ { "do": "draw" } ] },
            { "id": "T_JUGGLER", "name": "Juggler", "type": "minion", "cost": 2, "attack": 2, "health": 2,
              "triggers": [ { "on": "minionSummoned", "scope": "otherFriendlyMinion",
                              "effects": [ { "do": "damage", "amount": 1, "to": "randomEnemyCharacter" } ] } ] },
            { "id": "T_PACK_LEADER", "name": "Pack Leader", "type": "minion", "cost": 2, "attack": 2, "health": 2,
              "auras": [ { "attack": 1, "to": "adjacent" } ] },
            { "id": "T_SMITH", "name": "Smith", "type": "minion", "class": "warrior", "cost": 2, "attack": 1, "health": 4,
              "triggers": [ { "on": "damageTaken", "scope": "friendlyMinion", "effects": [ { "do": "gainArmor", "amount": 1 } ] } ] },
            { "id": "T_CAPTAIN", "name": "Captain", "type": "minion", "cost": 3, "attack": 2, "health": 2,
              "auras": [ { "attack": 1, "to": "otherFriendlyMinions" } ] },
            { "id": "T_CLERIC", "name": "Cleric", "type": "minion", "cost": 3, "attack": 3, "health": 2, "target": "friendlyMinion",
              "battlecry": [ { "do": "buff", "attack": 1, "health": 1, "to": "target" } ] },
            { "id": "T_SUFFERER", "name": "Sufferer", "type": "minion", "cost": 3, "attack": 1, "health": 3,
              "triggers": [ { "on": "damageTaken", "scope": "self", "effects": [ { "do": "draw" } ] } ] },
            { "id": "T_DUELIST", "name": "Duelist", "type": "minion", "cost": 3, "attack": 2, "health": 3, "keywords": ["windfury"] },
            { "id": "T_VIPER", "name": "Viper", "type": "minion", "cost": 3, "attack": 2, "health": 3, "keywords": ["poisonous"] },
            { "id": "T_SCRAP_GOLEM", "name": "Scrap Golem", "type": "minion", "cost": 3, "attack": 2, "health": 3,
              "deathrattle": [ { "do": "summon", "card": "T_BROKEN_GOLEM" } ] },
            { "id": "T_HUSHBIRD", "name": "Hushbird", "type": "minion", "cost": 3, "attack": 2, "health": 1, "target": "anyMinion",
              "battlecry": [ { "do": "silence", "to": "target" } ] },
            { "id": "T_BRUTE", "name": "Brute", "type": "minion", "cost": 4, "attack": 4, "health": 5 },
            { "id": "T_FROST_GOLEM", "name": "Frost Golem", "type": "minion", "class": "mage", "cost": 4, "attack": 3, "health": 6, "keywords": ["freeze"] },
            { "id": "T_MOURNER", "name": "Mourner", "type": "minion", "cost": 4, "attack": 4, "health": 2,
              "triggers": [ { "on": "minionDied", "scope": "otherFriendlyMinion", "effects": [ { "do": "draw" } ] } ] },
            { "id": "T_GIANT", "name": "Giant", "type": "minion", "cost": 6, "attack": 6, "health": 7 },

            // Spells
            { "id": "T_MISSILES", "name": "Missiles", "type": "spell", "class": "mage", "cost": 1,
              "effects": [ { "do": "splitDamage", "amount": 3, "among": "enemyCharacters" } ] },
            { "id": "T_DARKBOLT", "name": "Dark Bolt", "type": "spell", "class": "warlock", "cost": 1, "target": "anyMinion",
              "effects": [ { "do": "damage", "amount": 1, "to": "target" }, { "do": "draw", "if": "targetDied" } ] },
            { "id": "T_SHOCKWAVE", "name": "Shockwave", "type": "spell", "class": "mage", "cost": 2,
              "effects": [ { "do": "damage", "amount": 1, "to": "enemyMinions" } ] },
            { "id": "T_ICEBOLT", "name": "Ice Bolt", "type": "spell", "class": "mage", "cost": 2, "target": "anyCharacter",
              "effects": [ { "do": "damage", "amount": 3, "to": "target" }, { "do": "freeze", "to": "target" } ] },
            { "id": "T_INSIGHT", "name": "Insight", "type": "spell", "class": "mage", "cost": 3,
              "effects": [ { "do": "draw", "count": 2 } ] },
            { "id": "T_BULWARK", "name": "Bulwark", "type": "spell", "class": "warrior", "cost": 3,
              "effects": [ { "do": "gainArmor", "amount": 5 }, { "do": "draw" } ] },
            { "id": "T_BLAZE", "name": "Blaze", "type": "spell", "class": "mage", "cost": 4, "target": "anyCharacter",
              "effects": [ { "do": "damage", "amount": 6, "to": "target" } ] },
            { "id": "T_INFERNO", "name": "Inferno", "type": "spell", "class": "warlock", "cost": 4,
              "effects": [ { "do": "damage", "amount": 3, "to": "allCharacters" } ] },
            { "id": "T_BLESSING", "name": "Blessing", "type": "spell", "class": "paladin", "cost": 4, "target": "anyMinion",
              "effects": [ { "do": "buff", "attack": 4, "health": 4, "to": "target" } ] },
            { "id": "T_SLAY", "name": "Slay", "type": "spell", "class": "rogue", "cost": 5, "target": "enemyMinion",
              "effects": [ { "do": "destroy", "to": "target" } ] },

            // Weapons
            { "id": "T_GREATAXE", "name": "Greataxe", "type": "weapon", "class": "warrior", "cost": 5, "attack": 5, "durability": 2 }
          ]
        }
        """;

    /// <summary>
    /// The shaman totems use Hearthstone's ids (the Totemic Call script summons them by id),
    /// so they are kept apart: <see cref="On"/> doesn't add them next to the built-in cards.
    /// </summary>
    public const string TotemsJson = """
        {
          "set": "TEST",
          "cards": [
            { "id": "CS2_050", "name": "Flame Totem", "type": "minion", "cost": 1, "attack": 1, "health": 1, "race": "totem", "collectible": false },
            { "id": "CS2_051", "name": "Stone Totem", "type": "minion", "cost": 1, "attack": 0, "health": 2, "race": "totem", "keywords": ["taunt"], "collectible": false },
            { "id": "NEW1_009", "name": "Mending Totem", "type": "minion", "cost": 1, "attack": 0, "health": 2, "race": "totem", "collectible": false,
              "triggers": [ { "on": "turnEnd", "effects": [ { "do": "heal", "amount": 1, "to": "friendlyMinions" } ] } ] },
            { "id": "CS2_052", "name": "Wind Totem", "type": "minion", "cost": 1, "attack": 0, "health": 2, "race": "totem", "spellDamage": 1, "collectible": false }
          ]
        }
        """;

    private static readonly Lazy<CardDatabase> Cards =
        new(() => CardDatabase.Empty.With(("test-cards.json", Json), ("test-totems.json", TotemsJson)));

    /// <summary>All test cards.</summary>
    public static CardDatabase Database => Cards.Value;

    /// <summary>Adds the test cards (without totems) to another database, e.g. built-in behaviour + imported data.</summary>
    public static CardDatabase On(CardDatabase database) => database.With(("test-cards.json", Json));

    /// <summary>Test cards plus extra test-only cards written in JSON.</summary>
    public static CardDatabase With(string cardsJson) =>
        Database.With(("extra.json", $$"""{ "set": "TEST", "cards": [ {{cardsJson}} ] }"""));

    private static CardDefinition Get(string id) => Database.Get(id);

    // Core
    public static CardDefinition Coin => Get("T_COIN");
    public static CardDefinition MageHero => Get("T_HERO_MAGE");
    public static CardDefinition WarlockHero => Get("T_HERO_WARLOCK");
    public static CardDefinition WarriorHero => Get("T_HERO_WARRIOR");
    public static CardDefinition RogueHero => Get("T_HERO_ROGUE");
    public static CardDefinition PaladinHero => Get("T_HERO_PALADIN");
    public static CardDefinition HunterHero => Get("T_HERO_HUNTER");
    public static CardDefinition DruidHero => Get("T_HERO_DRUID");
    public static CardDefinition PriestHero => Get("T_HERO_PRIEST");
    public static CardDefinition ShamanHero => Get("T_HERO_SHAMAN");
    public static CardDefinition BrokenGolem => Get("T_BROKEN_GOLEM");
    public static CardDefinition MendingTotem => Get("NEW1_009");
    public static CardDefinition Dagger => Get("T_DAGGER");

    // Minions
    public static CardDefinition Mote => Get("T_MOTE");
    public static CardDefinition Footman => Get("T_FOOTMAN");
    public static CardDefinition Charger => Get("T_CHARGER");
    public static CardDefinition Archer => Get("T_ARCHER");
    public static CardDefinition Medic => Get("T_MEDIC");
    public static CardDefinition Novice => Get("T_NOVICE");
    public static CardDefinition Prowler => Get("T_PROWLER");
    public static CardDefinition Taskmaster => Get("T_TASKMASTER");
    public static CardDefinition SpellEater => Get("T_SPELL_EATER");
    public static CardDefinition Shade => Get("T_SHADE");
    public static CardDefinition Brawler => Get("T_BRAWLER");
    public static CardDefinition Turtle => Get("T_TURTLE");
    public static CardDefinition Guard => Get("T_GUARD");
    public static CardDefinition Apprentice => Get("T_APPRENTICE");
    public static CardDefinition Fiend => Get("T_FIEND");
    public static CardDefinition Scavenger => Get("T_SCAVENGER");
    public static CardDefinition Juggler => Get("T_JUGGLER");
    public static CardDefinition PackLeader => Get("T_PACK_LEADER");
    public static CardDefinition Smith => Get("T_SMITH");
    public static CardDefinition Captain => Get("T_CAPTAIN");
    public static CardDefinition Cleric => Get("T_CLERIC");
    public static CardDefinition Sufferer => Get("T_SUFFERER");
    public static CardDefinition Duelist => Get("T_DUELIST");
    public static CardDefinition Viper => Get("T_VIPER");
    public static CardDefinition ScrapGolem => Get("T_SCRAP_GOLEM");
    public static CardDefinition Hushbird => Get("T_HUSHBIRD");
    public static CardDefinition Brute => Get("T_BRUTE");
    public static CardDefinition FrostGolem => Get("T_FROST_GOLEM");
    public static CardDefinition Mourner => Get("T_MOURNER");
    public static CardDefinition Giant => Get("T_GIANT");

    // Spells and weapons
    public static CardDefinition Missiles => Get("T_MISSILES");
    public static CardDefinition DarkBolt => Get("T_DARKBOLT");
    public static CardDefinition Shockwave => Get("T_SHOCKWAVE");
    public static CardDefinition IceBolt => Get("T_ICEBOLT");
    public static CardDefinition Insight => Get("T_INSIGHT");
    public static CardDefinition Bulwark => Get("T_BULWARK");
    public static CardDefinition Blaze => Get("T_BLAZE");
    public static CardDefinition Inferno => Get("T_INFERNO");
    public static CardDefinition Blessing => Get("T_BLESSING");
    public static CardDefinition Slay => Get("T_SLAY");
    public static CardDefinition Greataxe => Get("T_GREATAXE");
}

/// <summary>Test decks built from <see cref="TestCards"/>.</summary>
internal static class TestDecks
{
    public static PlayerSetup Mage(string name = "Mage") => Build(name, TestCards.MageHero,
        "T_SPELL_EATER", "T_MISSILES", "T_NOVICE", "T_PROWLER", "T_ICEBOLT", "T_JUGGLER", "T_APPRENTICE", "T_SCAVENGER",
        "T_INSIGHT", "T_SCRAP_GOLEM", "T_HUSHBIRD", "T_BLAZE", "T_FROST_GOLEM", "T_BRUTE", "T_SHOCKWAVE");

    public static PlayerSetup Warlock(string name = "Warlock") => Build(name, TestCards.WarlockHero,
        "T_DARKBOLT", "T_SHADE", "T_TASKMASTER", "T_ARCHER", "T_FIEND", "T_PACK_LEADER", "T_SUFFERER", "T_CAPTAIN",
        "T_VIPER", "T_DUELIST", "T_CLERIC", "T_INFERNO", "T_MOURNER", "T_MEDIC", "T_GIANT");

    public static PlayerSetup Warrior(string name = "Warrior") => Build(name, TestCards.WarriorHero,
        "T_NOVICE", "T_PROWLER", "T_SMITH", "T_SCAVENGER", "T_BRAWLER", "T_GUARD", "T_SUFFERER", "T_BULWARK",
        "T_SCRAP_GOLEM", "T_CHARGER", "T_TURTLE", "T_MOURNER", "T_BRUTE", "T_GREATAXE", "T_GIANT");

    private static PlayerSetup Build(string name, CardDefinition hero, params string[] twoOfEach) => new()
    {
        Name = name,
        Hero = hero,
        Deck = twoOfEach.SelectMany(id => new[] { TestCards.Database.Get(id), TestCards.Database.Get(id) }).ToList(),
    };
}
