using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;
using BrewStone.Net;

// Dedicated match server for two players.
//   dotnet run --project server/BrewStone.Server            (or the published ./BrewStone.Server)
// Formats: --format ID[,ID...] (default: every built-in format, the default one first; "none" is a
// game without deck checks). Players choose one of them in the lobby; the first is chosen at the start.
// Card data: every format needs the data of its build, cards-cache/hsjson-<build>-<lang>.json next to
// the server or in the current folder; missing files are downloaded from HearthstoneJSON (--lang ruRU;
// --no-download to forbid that). A format without data is left out. --data DIR looks for the files
// there instead; --data FILE gives the data of a single format.
// Options: --port N (7777), --cheats (debug panel for both players), --show-decks (players see each
//          other's decks in the lobby), --name TEXT.

var options = ParseOptions(args);
var lang = options.GetValueOrDefault("lang", "ruRU");
var formatIds = options.TryGetValue("format", out var formatList)
    ? formatList.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList()
    : GameFormat.BuiltIn.OrderByDescending(f => f.IsDefault).Select(f => f.Id).ToList();
List<GameFormat?> wanted;
try
{
    wanted = formatIds.Select(id => id == ServerFormat.NoFormatId ? null : GameFormat.Get(id)).ToList();
}
catch (KeyNotFoundException e)
{
    Console.WriteLine(e.Message);
    return 1;
}

options.TryGetValue("data", out var data);
if (data is not null && File.Exists(data) && wanted.Count != 1)
{
    Console.WriteLine("--data FILE is the data of one format; pass --format ID, or --data DIR with a file per build.");
    return 1;
}

var formats = new List<ServerFormat>();
var loaded = new Dictionary<string, string>();
foreach (var format in wanted)
{
    var build = (format ?? GameFormat.Default).Build ?? "";
    var name = format?.Name ?? "Без проверки колод";
    var path = data is not null && File.Exists(data) ? data : await FindData(build);
    if (path is null)
    {
        Console.WriteLine($"Format '{format?.Id ?? ServerFormat.NoFormatId}' left out: no card data for build {build}.");
        continue;
    }

    try
    {
        // Cards work as in the format's patch; the data has to be from the format's build.
        var builtIn = format is null ? CardDatabase.Default : CardDatabase.ForFormat(format);
        var (cards, report) = builtIn.WithCardData((Path.GetFileName(path), File.ReadAllText(path)));
        if (format?.Build is { } formatBuild && cards.DataBuild is { } dataBuild && dataBuild != formatBuild)
        {
            Console.WriteLine($"Format '{format.Id}' left out: {path} is from build {dataBuild}, the format needs build {formatBuild}.");
            continue;
        }

        if (format?.Id == "standard-witchwood-release")
        {
            var set = cards.All.Where(c => c.Set == "GILNEAS" && c.Collectible).ToList();
            if (set.Count != 135 || set.Any(c => !c.IsImplemented || c.IsAwaitingData))
            {
                Console.WriteLine($"Format '{format.Id}' left out: incomplete/outdated data; import build 23966 again.");
                continue;
            }
        }
        formats.Add(new ServerFormat(format, cards));
        Console.WriteLine($"Format: {name} — {path} ({report.Updated.Count} cards with our behaviour, {report.Added.Count} more).");
    }
    catch (Exception e) when (e is CardDataException or IOException or NotSupportedException)
    {
        Console.WriteLine($"Format '{format?.Id ?? ServerFormat.NoFormatId}' left out: {e.Message}");
    }
}

if (formats.Count == 0)
{
    Console.WriteLine("No format has card data: nothing to play. Pass --data or allow the download.");
    return 1;
}

using var server = new MatchServer(new MatchServerOptions
{
    Formats = formats,
    AllowCheats = options.ContainsKey("cheats"),
    ShowDecks = options.ContainsKey("show-decks"),
    Port = int.Parse(options.GetValueOrDefault("port", MatchServer.DefaultPort.ToString())),
    Name = options.GetValueOrDefault("name", "BrewStone"),
    Log = line => Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {line}"),
});
server.Start();

Console.WriteLine($"Formats: {string.Join(", ", formats.Select(f => f.Id))} (players choose in the lobby). Cheats: {(options.ContainsKey("cheats") ? "on" : "off")}. "
                  + $"Decks in the lobby: {(options.ContainsKey("show-decks") ? "shown" : "hidden")}.");
Console.WriteLine($"Players connect to this computer's address, port {server.Port}. Ctrl+C stops the server.");

var stopped = new TaskCompletionSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stopped.TrySetResult();
};
AppDomain.CurrentDomain.ProcessExit += (_, _) => stopped.TrySetResult();
await stopped.Task;
return 0;

// The data file of a build: in --data DIR, or in cards-cache/ next to the server or in the current
// folder; downloaded into cards-cache/ next to the server if it's in neither (unless --no-download).
async Task<string?> FindData(string build)
{
    if (loaded.TryGetValue(build, out var known))
        return known;

    var fileName = CardDataDownloader.FileName(build, lang);
    var folders = data is not null && Directory.Exists(data)
        ? new[] { data }
        : new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() }.Select(dir => Path.Combine(dir, "cards-cache")).ToArray();
    var path = folders.Select(dir => Path.Combine(dir, fileName)).FirstOrDefault(File.Exists);

    if (path is null && data is null && !options.ContainsKey("no-download"))
    {
        var cacheDir = Path.Combine(AppContext.BaseDirectory, "cards-cache");
        Console.WriteLine($"No card data for build {build}: downloading it ({lang}) from HearthstoneJSON into {cacheDir}.");
        Console.WriteLine("Card data is (c) Blizzard Entertainment; it stays on this machine.");
        try
        {
            (_, path) = await CardDataDownloader.DownloadAsync(build, lang, cacheDir, Console.WriteLine);
        }
        catch (IOException e)
        {
            Console.WriteLine($"Download failed: {e.Message}");
            Console.WriteLine($"Copy {fileName} from a computer that has it (cards-cache/ next to the game).");
        }
    }

    if (path is not null)
        loaded[build] = path;
    return path;
}

static Dictionary<string, string> ParseOptions(string[] args)
{
    var result = new Dictionary<string, string>();
    for (var i = 0; i < args.Length; i++)
    {
        if (!args[i].StartsWith("--", StringComparison.Ordinal))
            continue;
        var hasValue = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal);
        result[args[i][2..]] = hasValue ? args[++i] : "true";
    }

    return result;
}
