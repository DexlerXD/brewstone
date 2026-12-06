using BrewStone.Engine.Cards;

namespace BrewStone.Engine.Decks;

/// <summary>Shared client/server checks for complete imported data of an opened snapshot.</summary>
public static class FormatCardData
{
    public static void Validate(CardDatabase cards, GameFormat format)
    {
        if (format.RequiredCardSet is not { } set) return;
        if (format.Build is not { } build || cards.DataBuild != build)
            throw new InvalidDataException($"Format '{format.Id}' requires labelled card data from build {format.Build}; got {cards.DataBuild ?? "unknown"}.");
        var expansion = cards.All.Where(c => c.Set == set && c.Collectible).ToList();
        if (expansion.Count != format.RequiredCollectibleCards || expansion.Any(c => !c.IsImplemented || c.IsAwaitingData))
            throw new InvalidDataException($"Incomplete/outdated {set} data for '{format.Id}'; import build {build} again (expected {format.RequiredCollectibleCards} ready collectible cards).");
        var pool = cards.All.Where(c => format.Allows(c) && DeckRules.IsDeckable(c)).ToList();
        if ((format.RequiredDeckableCards > 0 && pool.Count != format.RequiredDeckableCards)
            || pool.Count(c => c.IsImplemented) < format.RequiredImplementedCards)
            throw new InvalidDataException($"Incomplete Standard pool for '{format.Id}'; import build {build} again.");
    }
}
