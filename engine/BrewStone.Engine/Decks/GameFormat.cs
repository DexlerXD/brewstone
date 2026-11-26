using System.Text.Json;
using BrewStone.Engine.Cards;

namespace BrewStone.Engine.Decks;

/// <summary>
/// A game format: which patch's rules it is played by, which game build the card data should
/// come from and which cards are legal. Built-in formats live in Data/Formats.
/// </summary>
public sealed record GameFormat
{
    private static readonly Lazy<IReadOnlyList<GameFormat>> AllFormats = new(LoadBuiltIn);
    private static readonly Lazy<IReadOnlyList<GameFormat>> BuiltInFormats = new(
        () => AllFormats.Value.Where(f => !f.IsInDevelopment).ToList());
    private static readonly Lazy<IReadOnlyList<GameFormat>> DevelopmentFormats = new(
        () => AllFormats.Value.Where(f => f.IsInDevelopment).ToList());

    public required string Id { get; init; }

    public required string Name { get; init; }

    /// <summary>
    /// The Hearthstone patch the format is from ("10.0.0.22611"): the game is played by its
    /// rules (<see cref="Rules"/>).
    /// </summary>
    public required string Patch { get; init; }

    /// <summary>The day of the patch ("2017-12-07"), for people.</summary>
    public string? Date { get; init; }

    /// <summary>HearthstoneJSON build the card data should be imported from.</summary>
    public string? Build { get; init; }

    /// <summary>The format used when none is chosen (deck import, default card data build).</summary>
    public bool IsDefault { get; init; }

    /// <summary>Incomplete format: available by explicit id for development, excluded from menus
    /// and the server's default list (<see cref="BuiltIn"/>).</summary>
    public bool IsInDevelopment { get; init; }

    /// <summary>A playable historical snapshot requires this entire expansion in its imported data.</summary>
    public string? RequiredCardSet { get; init; }
    public int RequiredCollectibleCards { get; init; }
    public int RequiredDeckableCards { get; init; }
    public int RequiredImplementedCards { get; init; }

    /// <summary>The rules of the format's patch.</summary>
    /// <exception cref="NotSupportedException">The engine doesn't model that patch's rules.</exception>
    public RuleSet Rules => RuleSet.For(RuleSet.ParsePatch(Patch));

    /// <summary>Allowed sets. Empty means every set.</summary>
    public IReadOnlyList<string> Sets { get; init; } = Array.Empty<string>();

    /// <summary>Card ids that are not allowed even if their set is.</summary>
    public IReadOnlyList<string> Banned { get; init; } = Array.Empty<string>();

    /// <summary>Formats offered in menus and by default on the server.</summary>
    public static IReadOnlyList<GameFormat> BuiltIn => BuiltInFormats.Value;

    /// <summary>Incomplete snapshots for explicit import/report/testing only.</summary>
    public static IReadOnlyList<GameFormat> InDevelopment => DevelopmentFormats.Value;

    /// <summary>The built-in format marked as default.</summary>
    public static GameFormat Default => BuiltIn.Single(f => f.IsDefault);

    public static GameFormat Get(string id) =>
        AllFormats.Value.FirstOrDefault(f => f.Id == id)
        ?? throw new KeyNotFoundException(
            $"Unknown format '{id}'. Available: {string.Join(", ", BuiltIn.Select(f => f.Id))}.");

    public bool Allows(CardDefinition card) =>
        (Sets.Count == 0 || Sets.Contains(card.Set)) && !Banned.Contains(card.Id);

    /// <exception cref="FormatException">Not a valid format file.</exception>
    public static GameFormat Parse(string json)
    {
        GameFormat? format;
        try
        {
            format = JsonSerializer.Deserialize<GameFormat>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
        }
        catch (JsonException e)
        {
            throw new FormatException($"Invalid format file: {e.Message}", e);
        }

        if (format is null)
            throw new FormatException("Empty format file.");

        if (format.IsInDevelopment && format.IsDefault)
            throw new FormatException($"Format '{format.Id}': an in-development format can't be the default.");

        var patch = RuleSet.ParsePatch(format.Patch);
        if (format.Build is { } build && patch.Revision >= 0 && build != patch.Revision.ToString())
            throw new FormatException($"Format '{format.Id}': build {build} doesn't match patch {format.Patch}.");
        return format;
    }

    private static IReadOnlyList<GameFormat> LoadBuiltIn()
    {
        var assembly = typeof(GameFormat).Assembly;
        return assembly
            .GetManifestResourceNames()
            .Where(name => name.Contains(".Data.Formats.") && name.EndsWith(".json", StringComparison.Ordinal))
            .OrderBy(name => name, StringComparer.Ordinal)
            .Select(name => Parse(CardDatabase.ReadResource(assembly, name)))
            .OrderBy(format => format.Sets.Count == 0) // Standard snapshots chronologically, then Wild.
            .ThenBy(format => format.Date, StringComparer.Ordinal)
            .ThenBy(format => format.Id, StringComparer.Ordinal)
            .ToList();
    }
}
