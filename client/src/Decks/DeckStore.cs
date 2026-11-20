using System.Text.Json;
using Godot;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;

namespace BrewStone.Client.Decks;

/// <summary>A deck the player saved in the deck editor: a name and a (2017) deck code.</summary>
public sealed record SavedDeck(string Name, string Code, string? FormatId = null);

/// <summary>The player's saved decks (user://decks.json).</summary>
public static class DeckStore
{
    private const string FileName = "decks.json";

    private static string FullPath => Path.Combine(ProjectSettings.GlobalizePath("user://"), FileName);

    public static bool MatchesFormat(SavedDeck deck, GameFormat? format, CardDatabase? cards)
    {
        if (deck.FormatId is { } id) return id == (format?.Id ?? "none");
        // Legacy saves have no format: infer compatibility without requiring a complete deck.
        if (format is null) return true;
        if (cards is null) return false;
        try
        {
            var setup = DeckImport.Read(deck.Code, cards, deck.Name).Setup;
            return setup.Deck.All(format.Allows);
        }
        catch (Exception e) when (e is ArgumentException or FormatException) { return false; }
    }

    public static List<SavedDeck> Load()
    {
        try
        {
            return File.Exists(FullPath)
                ? JsonSerializer.Deserialize<List<SavedDeck>>(File.ReadAllText(FullPath)) ?? new List<SavedDeck>()
                : new List<SavedDeck>();
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            GD.PushWarning($"Can't read {FullPath}: {e.Message}");
            return new List<SavedDeck>();
        }
    }

    public static void Save(IEnumerable<SavedDeck> decks)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FullPath)!);
        File.WriteAllText(FullPath, JsonSerializer.Serialize(decks.ToList(), new JsonSerializerOptions { WriteIndented = true }));
    }
}
