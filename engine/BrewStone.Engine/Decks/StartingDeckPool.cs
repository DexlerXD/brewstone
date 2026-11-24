using System.Text.Json;
using BrewStone.Engine.Cards;

namespace BrewStone.Engine.Decks;

/// <summary>Historical deck recipes used by cards that replace the starting deck and hero.</summary>
internal sealed record StartingDeckRecipe(string Name, string Hero, IReadOnlyList<string> Cards);

internal sealed record StartingDeckPool(IReadOnlyList<string> Builds, IReadOnlyList<StartingDeckRecipe> Decks)
{
    private static readonly Lazy<IReadOnlyDictionary<string, StartingDeckPool>> Pools = new(() =>
    {
        var assembly = typeof(StartingDeckPool).Assembly;
        var result = new Dictionary<string, StartingDeckPool>(StringComparer.Ordinal);
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.Contains(".Data.Decks.") && n.EndsWith(".json")))
        {
            using var doc = JsonDocument.Parse(CardDatabase.ReadResource(assembly, name));
            var root = doc.RootElement;
            var decks = root.GetProperty("decks").EnumerateArray().Select(d => new StartingDeckRecipe(
                d.GetProperty("name").GetString()!, d.GetProperty("hero").GetString()!,
                d.GetProperty("cards").EnumerateArray().Select(c => c.GetString()!).ToArray())).ToArray();
            result.Add(root.GetProperty("id").GetString()!, new StartingDeckPool(
                root.GetProperty("builds").EnumerateArray().Select(b => b.GetString()!).ToArray(), decks));
        }
        return result;
    });

    internal static StartingDeckPool Get(string id) => Pools.Value.TryGetValue(id, out var pool)
        ? pool : throw new ArgumentException($"Unknown starting deck pool '{id}'.");

    internal PlayerSetup Choose(PlayerSetup setup, CardDatabase cards, Rng rng)
    {
        if (cards.DataBuild is not { } build || !Builds.Contains(build))
            throw new ArgumentException("The starting deck recipes are not available for this card data build.");
        // Validate every recipe before choosing, so incomplete data cannot silently narrow the pool.
        foreach (var recipe in Decks)
        {
            var errors = DeckRules.Validate(cards.Get(recipe.Hero), recipe.Cards.Select(cards.Get).ToArray());
            if (errors.Count > 0) throw new ArgumentException($"Starting deck '{recipe.Name}': {string.Join("; ", errors)}");
        }
        var chosen = rng.Pick(Decks);
        return setup with { Hero = cards.Get(chosen.Hero), Deck = chosen.Cards.Select(cards.Get).ToArray() };
    }
}
