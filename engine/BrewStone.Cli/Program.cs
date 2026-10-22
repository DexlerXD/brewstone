using BrewStone.Cli;
using BrewStone.Engine.Cards;

// BrewStone command line.
//
//   play    (default) hotseat game in the terminal
//   import  download card data for a game build from HearthstoneJSON
//   report  how many cards of a format are implemented
//
// Examples:
//   dotnet run --project engine/BrewStone.Cli
//   dotnet run --project engine/BrewStone.Cli -- import --build 22611 --lang ruRU
//   dotnet run --project engine/BrewStone.Cli -- report --data cards-cache/hsjson-22611-ruRU.json --format standard-2017-12
//   dotnet run --project engine/BrewStone.Cli -- play --data cards-cache/hsjson-22611-ruRU.json --p1 <deck code> --p2 warlock

var command = args.Length > 0 && !args[0].StartsWith("--") ? args[0] : "play";
var options = Options.Parse(args.Length > 0 && !args[0].StartsWith("--") ? args[1..] : args);

try
{
    return command switch
    {
        "play" => PlayCommand.Run(options),
        "import" => await ImportCommand.Run(options),
        "report" => ReportCommand.Run(options),
        _ => Usage($"Unknown command '{command}'."),
    };
}
catch (CardDataException e)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}
catch (Exception e) when (e is ArgumentException or KeyNotFoundException or FormatException or IOException)
{
    Console.Error.WriteLine($"Error: {e.Message}");
    return 1;
}

static int Usage(string error)
{
    Console.Error.WriteLine(error);
    Console.Error.WriteLine("Commands: play (default), import, report. See the comment at the top of Program.cs.");
    return 1;
}
