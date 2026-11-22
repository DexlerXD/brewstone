using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;
using Godot;

namespace BrewStone.Client.Menu;

/// <summary>
/// Finds and loads card data (imported HearthstoneJSON snapshots, one file per game build).
/// A format is played with the data of its build and the behaviour of its patch
/// (<see cref="CardDatabase.ForFormat"/>). Loaded databases are kept, so going back to the menu
/// and starting again is instant.
/// </summary>
public static class CardDataStore
{
    public const string DefaultLocale = "ruRU";

    /// <summary>The build of the default format.</summary>
    public static string DefaultBuild => GameFormat.Default.Build ?? "22611";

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

    /// <summary>The build a format's data comes from (the default build for "no format").</summary>
    public static string BuildOf(GameFormat? format) => format?.Build ?? DefaultBuild;

    /// <summary>Where the data of a build is (or will be, once downloaded).</summary>
    public static string PathFor(string build) =>
        Path.Combine(CacheDirectory, CardDataDownloader.FileName(build, DefaultLocale));

    /// <summary>Whether the data of a build is in the cache.</summary>
    public static bool Has(string build) => File.Exists(PathFor(build));

    /// <summary>The default build's file if it exists, else any data file in the cache.</summary>
    public static string? FindDefault()
    {
        var preferred = PathFor(DefaultBuild);
        if (File.Exists(preferred))
            return preferred;

        var directory = CacheDirectory;
        return Directory.Exists(directory)
            ? Directory.GetFiles(directory, "*.json").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()
            : null;
    }

    /// <summary>Downloads the data of a build into the cache. Returns the saved path.</summary>
    public static async Task<(ConversionResult Result, string Path)> DownloadAsync(string build) =>
        await CardDataDownloader.DownloadAsync(build, DefaultLocale, CacheDirectory);

    /// <summary>
    /// Loads a data file for a format: the built-in cards of the format's patch with the file's data.
    /// For a server format unknown locally, <paramref name="serverBuild"/> gives the expected data build.
    /// Throws if the file can't be read or its build label conflicts with the expected build.
    /// </summary>
    public static (CardDatabase Cards, CardDataReport Report) Load(string path, GameFormat? format, string? serverBuild = null)
    {
        var full = Path.GetFullPath(path);
        var builtIn = format is null ? CardDatabase.Default : CardDatabase.ForFormat(format);
        var key = $"{full}|{builtIn.Patch}";
        var modified = File.GetLastWriteTimeUtc(full);
        if (!Loaded.TryGetValue(key, out var cached) || cached.Modified != modified)
        {
            var (cards, report) = builtIn.WithCardData((Path.GetFileName(full), File.ReadAllText(full)));
            cached = (modified, cards, report);
            Loaded[key] = cached;
        }

        if ((format?.Build ?? serverBuild) is { } build && cached.Cards.DataBuild is { } dataBuild && dataBuild != build)
        {
            var target = format is null ? "серверу" : $"формату «{format.Name}»";
            throw new InvalidDataException(
                $"Данные карт из билда {dataBuild}, а {target} нужен билд {build}. Скачайте его в главном меню.");
        }

        if (format?.Id == "standard-witchwood-release")
        {
            var set = cached.Cards.All.Where(c => c.Set == "GILNEAS" && c.Collectible).ToList();
            if (set.Count != 135 || set.Any(c => !c.IsImplemented || c.IsAwaitingData))
                throw new InvalidDataException("Данные Ведьминого леса неполные или устарели. Скачайте билд 23966 заново в главном меню.");
        }
        return (cached.Cards, cached.Report);
    }

    /// <summary>
    /// The cards of a format from the cache (its build's file), or null with the reason: the file
    /// isn't downloaded yet or can't be loaded.
    /// </summary>
    public static CardDatabase? TryLoad(GameFormat? format, out string? error)
    {
        var path = format is null ? Settings.DataPath : PathFor(BuildOf(format));
        if (path is null || !File.Exists(path))
        {
            error = $"Нет данных карт билда {BuildOf(format)}: скачайте их в главном меню.";
            return null;
        }

        try
        {
            error = null;
            return Load(path, format).Cards;
        }
        catch (Exception e)
        {
            error = $"Не удалось загрузить данные карт: {e.Message}";
            return null;
        }
    }
}
