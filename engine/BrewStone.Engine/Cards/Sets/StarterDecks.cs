namespace BrewStone.Engine.Cards.Sets;

/// <summary>Ready-made decks for quick test games, built from the card database.</summary>
public static class StarterDecks
{
    public static PlayerSetup Mage(string playerName = "Mage", CardDatabase? cards = null) =>
        Build(playerName, "HERO_08", cards,
            "NEW1_012", // Mana Wyrm
            "EX1_277",  // Arcane Missiles
            "EX1_008",  // Argent Squire
            "EX1_010",  // Worgen Infiltrator
            "CS2_024",  // Frostbolt
            "NEW1_019", // Knife Juggler
            "CS2_142",  // Kobold Geomancer
            "EX1_096",  // Loot Hoarder
            "CS2_023",  // Arcane Intellect
            "EX1_556",  // Harvest Golem
            "CS2_203",  // Ironbeak Owl
            "CS2_029",  // Fireball
            "CS2_033",  // Water Elemental
            "CS2_182",  // Chillwind Yeti
            "CS2_032"); // Flamestrike

    public static PlayerSetup Warlock(string playerName = "Warlock", CardDatabase? cards = null) =>
        Build(playerName, "HERO_07", cards,
            "EX1_302",  // Mortal Coil
            "CS2_065",  // Voidwalker
            "CS2_188",  // Abusive Sergeant
            "CS2_189",  // Elven Archer
            "EX1_306",  // Succubus
            "EX1_162",  // Dire Wolf Alpha
            "EX1_007",  // Acolyte of Pain
            "CS2_122",  // Raid Leader
            "EX1_170",  // Emperor Cobra
            "EX1_021",  // Thrallmar Farseer
            "EX1_019",  // Shattered Sun Cleric
            "CS2_062",  // Hellfire
            "EX1_595",  // Cult Master
            "CS2_117",  // Earthen Ring Farseer
            "CS2_200"); // Boulderfist Ogre

    public static PlayerSetup Warrior(string playerName = "Warrior", CardDatabase? cards = null) =>
        Build(playerName, "HERO_01", cards,
            "EX1_008",  // Argent Squire
            "EX1_010",  // Worgen Infiltrator
            "EX1_402",  // Armorsmith
            "EX1_096",  // Loot Hoarder
            "CS2_172",  // Bloodfen Raptor
            "CS2_121",  // Frostwolf Grunt
            "EX1_007",  // Acolyte of Pain
            "EX1_606",  // Shield Block
            "EX1_556",  // Harvest Golem
            "CS2_124",  // Wolfrider
            "CS2_125",  // Ironfur Grizzly
            "EX1_595",  // Cult Master
            "CS2_182",  // Chillwind Yeti
            "CS2_112",  // Arcanite Reaper
            "CS2_200"); // Boulderfist Ogre

    private static PlayerSetup Build(string playerName, string heroId, CardDatabase? cards, params string[] twoOfEach)
    {
        cards ??= CardDatabase.Default;
        return new PlayerSetup
        {
            Name = playerName,
            Hero = cards.Get(heroId),
            Deck = twoOfEach.SelectMany(id => new[] { cards.Get(id), cards.Get(id) }).ToList(),
        };
    }
}
