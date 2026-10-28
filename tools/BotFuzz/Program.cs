// Bot games on real card data: plays many games between two bots and reports crashes, engine
// errors and games that got stuck. The quickest check that a change to the engine broke nothing.
//
//   dotnet run --project tools/BotFuzz -- <card data .json> <games> [--format <id>] [--focus <ids.txt>]
//
// --focus: a file with card ids, one per line; decks are built mostly from them, and the
// report lists those never played.
// --from N: start at game N (to replay one game: <games> = N + 1). A stuck game is printed
// with its last events.
using BrewStone.Engine;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Events;
using BrewStone.Engine.Hosting;

if (args.Length < 2)
{
    Console.WriteLine("Usage: BotFuzz <card data .json> <games> [--format standard-2017-12] [--focus ids.txt] (the data must be from the format's build)");
    return 2;
}

var games = int.Parse(args[1]);
var formatId = Option("--format") ?? GameFormat.Default.Id;
var format = GameFormat.Get(formatId);
var (cards, _) = CardDatabase.ForFormat(format).WithCardData(("data", File.ReadAllText(args[0])));
if (format.Build is { } build && cards.DataBuild is { } dataBuild && dataBuild != build)
{
    Console.WriteLine($"The card data is from build {dataBuild}, but format '{format.Id}' needs build {build}.");
    return 2;
}
var focus = Option("--focus") is { } focusFile
    ? File.ReadAllLines(focusFile).Select(l => l.Trim()).Where(l => l.Length > 0).ToHashSet()
    : null;
var classes = Enum.GetValues<CardClass>().Where(c => c != CardClass.Neutral).ToArray();

var played = new Dictionary<string, int>();
var errors = new Dictionary<string, int>();
int finished = 0, stuck = 0, crashes = 0;

for (var i = Option("--from") is { } from ? int.Parse(from) : 0; i < games; i++)
{
    var first = Focus(RandomDeck.Build(cards, classes[i % classes.Length], "A", format, i), i);
    var second = Focus(RandomDeck.Build(cards, classes[(i * 7 + 3) % classes.Length], "B", format, i + 1000), i + 500);
    using var session = new GameSession(
        new GameSetup { First = first, Second = second, Seed = (ulong)i, Cards = cards, Format = format },
        new SessionOptions
        {
            Bots = new Dictionary<int, IBot> { [0] = new SimpleBot(i), [1] = new SimpleBot(i + 1) },
            BotDelay = TimeSpan.Zero,
        });
    session.Start();

    var deadline = DateTime.UtcNow.AddSeconds(20);
    var over = false;
    while (DateTime.UtcNow < deadline && !over)
    {
        var update = session.WaitForUpdate(TimeSpan.FromSeconds(5));
        if (update is null)
            break;
        if (update is SessionCrashed crash)
        {
            Console.WriteLine($"CRASH in game {i}: {crash.Error[..Math.Min(400, crash.Error.Length)]}");
            crashes++;
            break;
        }

        if (update is EventsUpdate events)
        {
            foreach (var e in events.Events.OfType<CardPlayed>())
                played[e.CardDefinitionId] = played.GetValueOrDefault(e.CardDefinitionId) + 1;
        }

        if (update is CommandFailed { Error: var error } && error.StartsWith("Engine", StringComparison.Ordinal))
            errors[error] = errors.GetValueOrDefault(error) + 1;
        if (update.Views[0].Phase == GamePhase.Over)
            over = true;
        if (update.Views[0].Turn > 120)
            break;
    }

    if (over)
        finished++;
    else
    {
        stuck++;
        Console.WriteLine($"STUCK game {i}: turn {session.Game.Turn}, phase {session.Game.Phase}, log {session.Game.Log.Count}");
        foreach (var e in session.Game.Log.TakeLast(6))
            Console.WriteLine("  " + e);
    }
}

Console.WriteLine($"format {formatId}: games {games}, finished {finished}, stuck {stuck}, crashes {crashes}, engine errors {errors.Values.Sum()}");
foreach (var (error, count) in errors.OrderByDescending(e => e.Value))
    Console.WriteLine($"{count}x {error}");
if (focus is not null)
    Console.WriteLine("never played: " + string.Join(" ", focus.Where(id => !played.ContainsKey(id))));
return crashes + errors.Count + stuck == 0 ? 0 : 1;

string? Option(string name)
{
    var at = Array.IndexOf(args, name);
    return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
}

// With --focus: up to 20 cards of the deck come from the focus list.
PlayerSetup Focus(PlayerSetup setup, int seed)
{
    if (focus is null)
        return setup;

    var heroClass = setup.Hero.Class;
    var rng = new Random(seed);
    var pool = cards.All.Where(c => focus.Contains(c.Id) && c.IsImplemented && c.IsUsableBy(heroClass))
        .OrderBy(_ => rng.Next())
        .ToList();
    var deck = new List<CardDefinition>();
    int Copies(CardDefinition c) => c.Rarity == Rarity.Legendary ? 1 : 2;
    foreach (var card in pool)
    {
        for (var k = 0; k < Copies(card) && deck.Count < 20; k++)
            deck.Add(card);
    }

    foreach (var card in setup.Deck)
    {
        if (deck.Count >= 30)
            break;
        if (deck.Count(d => d.Id == card.Id) < Copies(card))
            deck.Add(card);
    }

    return setup with { Deck = deck };
}
