using System.Text.Json;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;

namespace BrewStone.Engine.Tests;

// Small printed-data fixture, no network or archived card dumps. Behavior stays in the engine's JSON.
internal static class EvenOddTestCards
{
    public static readonly GameFormat Format = GameFormat.Get("standard-witchwood-release");
    public static readonly string[] BasicPowers =
        { "CS2_102", "CS2_049", "CS2_083b", "CS2_101", "DS1h_292", "CS2_017", "CS2_056", "CS2_034", "CS1h_001" };
    public static readonly string[] Classes =
        { "WARRIOR", "SHAMAN", "ROGUE", "PALADIN", "HUNTER", "DRUID", "WARLOCK", "MAGE", "PRIEST" };

    public static CardDatabase Load(string? omit = null)
    {
        var rows = new List<object>();
        void Add(string id, string type, int cost = 0, int attack = 0, int health = 0, int durability = 0,
            string cardClass = "NEUTRAL", bool collectible = false)
        {
            if (id != omit) rows.Add(new { id, name = id, type, cost, attack, health, durability, cardClass, collectible, set = "GILNEAS" });
        }
        for (var i = 0; i < Classes.Length; i++)
        {
            Add($"HERO_{i + 1:00}", "HERO", health: 30, cardClass: Classes[i]);
            Add(BasicPowers[i], "HERO_POWER", cost: 2, cardClass: Classes[i]);
            Add($"AT_132_{Classes[i]}", "HERO_POWER", cost: 2, cardClass: Classes[i]);
        }
        Add("CS2_082", "WEAPON", attack: 1, durability: 2);
        Add("AT_132_ROGUEt", "WEAPON", attack: 2, durability: 2);
        Add("CS2_101t", "MINION", cost: 1, attack: 1, health: 1);
        Add("CS2_050", "MINION", cost: 1, attack: 1, health: 1);
        foreach (var id in new[] { "CS2_051", "CS2_052", "NEW1_009" }) Add(id, "MINION", cost: 1, health: 2);
        Add("GIL_826", "MINION", cost: 9, attack: 7, health: 8, collectible: true);
        Add("GIL_692", "MINION", cost: 6, attack: 6, health: 5, collectible: true);
        var data = HearthstoneJsonConverter.Convert(JsonSerializer.Serialize(rows), build: "23966");
        return TestCards.On(CardDatabase.ForFormat(Format).WithCardData(("parity.json", data.Json)).Database);
    }
}
