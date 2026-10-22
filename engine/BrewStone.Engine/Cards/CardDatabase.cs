using BrewStone.Engine.Cards.Sets;

namespace BrewStone.Engine.Cards;

/// <summary>Lookup of all known cards by id.</summary>
public static class CardDatabase
{
    private static readonly Dictionary<string, CardDefinition> ById =
        BasicCards.All.ToDictionary(c => c.Id);

    public static IReadOnlyCollection<CardDefinition> All => ById.Values;

    public static CardDefinition Get(string id) =>
        ById.TryGetValue(id, out var card)
            ? card
            : throw new KeyNotFoundException($"Unknown card id '{id}'.");

    public static bool TryGet(string id, out CardDefinition? card) => ById.TryGetValue(id, out card);
}
