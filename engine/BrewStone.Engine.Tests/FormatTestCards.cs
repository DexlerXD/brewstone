using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;

namespace BrewStone.Engine.Tests;

// Small, offline printed-data fixtures. Historical stats are only supplied for the
// cards under test; built-in JSON still supplies their actual versioned behavior.
internal static class FormatTestCards
{
    public static CardDatabase Load(GameFormat format)
    {
        var cards = TestCards.On(CardDatabase.ForFormat(format));
        var attack = format.Build == "23576" ? 2 : 5;
        return cards.WithCardData(("snapshot.json", $$"""
            { "build": "{{format.Build}}", "cards": [
              { "id": "CFM_020", "name": "Raza the Chained", "type": "minion", "set": "GANGS",
                "class": "priest", "cost": 5, "attack": 5, "health": 5 },
              { "id": "LOOT_149", "name": "Corridor Creeper", "type": "minion", "set": "LOOTAPALOOZA",
                "cost": 7, "attack": {{attack}}, "health": 5 }
            ] }
            """)).Database;
    }
}
