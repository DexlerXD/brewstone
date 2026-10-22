using System.Text.Json;
using BrewStone.Engine.Cards;

namespace BrewStone.Engine.Decks;

/// <summary>
/// A game format: which game build the card data should come from and which
/// cards are legal. Built-in formats live in Data/Formats.
/// </summary>
public sealed record GameFormat
{
    private static readonly Lazy<IReadOnlyList<GameFormat>> BuiltInFormats = new(LoadBuiltIn);

    public required string Id { get; init; }

    public required string Name { get; init; }

    /// <summary>HearthstoneJSON build the card data should be imported from.</summary>
    public string? Build { get; init; }

    /// <summary>Allowed sets. Empty means every set.</summary>
    public IReadOnlyList<string> Sets { get; init; } = Array.Empty<string>();

    /// <summary>Card ids that are not allowed even if their set is.</summary>
    public IReadOnlyList<string> Banned { get; init; } = Array.Empty<string>();

    public static IReadOnlyList<GameFormat> BuiltIn => BuiltInFormats.Value;

    public static GameFormat Get(string id) =>
        BuiltIn.FirstOrDefault(f => f.Id == id)
        ?? throw new KeyNotFoundException(
            $"Unknown format '{id}'. Available: {string.Join(", ", BuiltIn.Select(f => f.Id))}.");

    public bool Allows(CardDefinition card) =>
        (Sets.Count == 0 || Sets.Contains(card.Set)) && !Banned.Contains(card.Id);

    public static GameFormat Parse(string json) =>
        JsonSerializer.Deserialize<GameFormat>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        }) ?? throw new FormatException("Empty format file.");

    private static IReadOnlyList<GameFormat> LoadBuiltIn()
    {
        var assembly = typeof(GameFormat).Assembly;
        return assembly
            .GetManifestResourceNames()
            .Where(name => name.Contains(".Data.Formats.") && name.EndsWith(".json", StringComparison.Ordinal))
            .OrderBy(name => name, StringComparer.Ordinal)
            .Select(name => Parse(CardDatabase.ReadResource(assembly, name)))
            .ToList();
    }
}
