using System.Text.Json;
using Godot;

namespace BrewStone.Client.Decks;

/// <summary>A deck the player saved in the deck editor: a name and a (2017) deck code.</summary>
public sealed record SavedDeck(string Name, string Code);

/// <summary>The player's saved decks (user://decks.json).</summary>
public static class DeckStore
{
    private const string FileName = "decks.json";

    private static string FullPath => Path.Combine(ProjectSettings.GlobalizePath("user://"), FileName);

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
