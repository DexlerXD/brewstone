using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;
using BrewStone.Net;

// Dedicated match server for two players.
//   dotnet run --project server/BrewStone.Server            (or the published ./BrewStone.Server)
// Card data: --data FILE or DIR. Without it the server looks for cards-cache/hsjson-<build>-<lang>.json
// next to itself and in the current folder, and downloads it from HearthstoneJSON if it's not there
// (--build, default: the format's build; --lang ruRU; --no-download to forbid that).
// Options: --port N (7777), --format ID (standard-2017-12; "none" turns deck checks off),
//          --cheats (debug panel for both players), --show-decks (players see each other's decks
//          in the lobby), --name TEXT.

var options = ParseOptions(args);
var formatId = options.GetValueOrDefault("format", GameFormat.Default.Id);
var format = formatId == "none" ? null : GameFormat.Get(formatId);
if (!options.TryGetValue("data", out var data))
{
    var build = options.GetValueOrDefault("build", (format ?? GameFormat.Default).Build ?? "");
    var lang = options.GetValueOrDefault("lang", "ruRU");
    var fileName = CardDataDownloader.FileName(build, lang);
    var candidates = new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() }
        .Select(dir => Path.Combine(dir, "cards-cache", fileName))
        .ToList();
    data = candidates.FirstOrDefault(File.Exists);

    if (data is null)
    {
        if (options.ContainsKey("no-download"))
        {
            Console.WriteLine($"No card data: {candidates[0]} is missing. Pass --data FILE or allow the download.");
            return 1;
        }

        var cacheDir = Path.Combine(AppContext.BaseDirectory, "cards-cache");
        Console.WriteLine($"No card data yet: downloading build {build} ({lang}) from HearthstoneJSON into {cacheDir}.");
        Console.WriteLine("Card data is (c) Blizzard Entertainment; it stays on this machine.");
        try
        {
            (_, data) = await CardDataDownloader.DownloadAsync(build, lang, cacheDir, Console.WriteLine);
        }
        catch (IOException e)
        {
            Console.WriteLine($"Download failed: {e.Message}");
            Console.WriteLine("Copy the file from a computer that has it (cards-cache/ next to the game) and pass --data FILE.");
            return 1;
        }
    }
}

if (!File.Exists(data) && !Directory.Exists(data))
{
    Console.WriteLine($"Card data not found: {data}");
    return 1;
}

Console.WriteLine($"Card data: {data}");
// Cards work as in the format's patch; the data has to be from the format's build.
var builtIn = format is null ? CardDatabase.Default : CardDatabase.ForFormat(format);
var (cards, report) = Directory.Exists(data)
    ? builtIn.WithCardDataDirectory(data)
    : builtIn.WithCardData((Path.GetFileName(data), File.ReadAllText(data)));
if (format?.Build is { } formatBuild && cards.DataBuild is { } dataBuild && dataBuild != formatBuild)
{
    Console.WriteLine($"The card data is from build {dataBuild}, but format '{format.Id}' needs build {formatBuild}.");
    return 1;
}
Console.WriteLine($"Card data: {report.Updated.Count} cards merged with our behaviour, {report.Added.Count} new.");

using var server = new MatchServer(new MatchServerOptions
{
    Cards = cards,
    Format = format,
    AllowCheats = options.ContainsKey("cheats"),
    ShowDecks = options.ContainsKey("show-decks"),
    Port = int.Parse(options.GetValueOrDefault("port", MatchServer.DefaultPort.ToString())),
    Name = options.GetValueOrDefault("name", "BrewStone"),
    Log = line => Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {line}"),
});
server.Start();

Console.WriteLine($"Format: {format?.Name ?? "any cards"}. Cheats: {(options.ContainsKey("cheats") ? "on" : "off")}. "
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
