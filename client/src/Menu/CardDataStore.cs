using BrewStone.Engine.Cards;
using Godot;

namespace BrewStone.Client.Menu;

/// <summary>
/// Finds and loads card data (an imported HearthstoneJSON snapshot). Loaded databases are kept,
/// so going back to the menu and starting again is instant.
/// </summary>
public static class CardDataStore
{
    public const string DefaultBuild = "22611";
    public const string DefaultLocale = "ruRU";

    private static readonly Dictionary<string, (DateTime Modified, CardDatabase Cards, CardDataReport Report)> Loaded = new();

    /// <summary>
    /// Where card data lives: the repository's cards-cache/ when running from the source tree
    /// (that's where the CLI importer puts it), otherwise the user data folder.
    /// </summary>
    public static string CacheDirectory
    {
        get
        {
            var project = ProjectSettings.GlobalizePath("res://");
            if (!string.IsNullOrEmpty(project) && Directory.Exists(project))
            {
                var root = Directory.GetParent(project.TrimEnd('/', '\\'))?.FullName;
                if (root is not null && Directory.Exists(Path.Combine(root, "engine")))
                    return Path.Combine(root, "cards-cache");
            }

            return Path.Combine(ProjectSettings.GlobalizePath("user://"), "cards-cache");
        }
    }

    /// <summary>The default build's file if it exists, else any data file in the cache.</summary>
    public static string? FindDefault()
    {
        var directory = CacheDirectory;
        var preferred = Path.Combine(directory, $"hsjson-{DefaultBuild}-{DefaultLocale}.json");
        if (File.Exists(preferred))
            return preferred;

        return Directory.Exists(directory)
            ? Directory.GetFiles(directory, "*.json").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()
            : null;
    }

    public static (CardDatabase Cards, CardDataReport Report) Load(string path)
    {
        var full = Path.GetFullPath(path);
        var modified = File.GetLastWriteTimeUtc(full);
        if (Loaded.TryGetValue(full, out var cached) && cached.Modified == modified)
            return (cached.Cards, cached.Report);

        var (cards, report) = CardDatabase.Default.WithCardData((Path.GetFileName(full), File.ReadAllText(full)));
        Loaded[full] = (modified, cards, report);
        return (cards, report);
    }
}
