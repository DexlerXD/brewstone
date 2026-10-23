using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;
using BrewStone.Net;

// Dedicated match server for two players.
//   dotnet run --project server/BrewStone.Server -- --data cards-cache/hsjson-22611-ruRU.json
// Options: --port N (7777), --format ID (standard-2017-12; "none" turns deck checks off),
//          --cheats (debug panel for both players), --show-decks (players see each other's decks
//          in the lobby), --name TEXT.

var options = ParseOptions(args);
if (!options.TryGetValue("data", out var data))
{
    Console.WriteLine("Card data is needed. Import it once and pass it with --data:");
    Console.WriteLine("  dotnet run --project engine/BrewStone.Cli -- import --build 22611 --lang ruRU");
    Console.WriteLine("  dotnet run --project server/BrewStone.Server -- --data cards-cache/hsjson-22611-ruRU.json");
    return 1;
}

var (cards, report) = Directory.Exists(data)
    ? CardDatabase.Default.WithCardDataDirectory(data)
    : CardDatabase.Default.WithCardData((Path.GetFileName(data), File.ReadAllText(data)));
Console.WriteLine($"Card data: {report.Updated.Count} cards merged with our behaviour, {report.Added.Count} new.");

var formatId = options.GetValueOrDefault("format", "standard-2017-12");
var format = formatId == "none" ? null : GameFormat.Get(formatId);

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
