using System.Text.Json;
using BrewStone.Engine;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Hosting;

// Offline acceptance recipes and card-data validation.
// WitchwoodDecks <converted data.json> [games per ordered pair] [format-id]
if (args.Length is < 1 or > 3)
{
    Console.Error.WriteLine("Usage: WitchwoodDecks <converted data.json> [games per ordered pair] [format-id]");
    return 2;
}
try
{
    var repeats = args.Length >= 2 ? int.Parse(args[1]) : 0;
    if (repeats < 0) throw new ArgumentException("Games per pair must be nonnegative.");
    var recipes = JsonSerializer.Deserialize<Recipes>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "witchwood-decks.json")),
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidDataException("Missing recipes.");
    var format = GameFormat.Get(args.Length == 3 ? args[2] : recipes.Format);
    if (format.Id is not ("standard-witchwood-release" or "standard-witchwood-final"))
        throw new ArgumentException("Choose a Witchwood format.");
    var cards = CardDatabase.ForFormat(format).WithCardData(("data.json", File.ReadAllText(args[0]))).Database;
    FormatCardData.Validate(cards, format);
    if (cards.DataBuild != format.Build) throw new ArgumentException($"Expected build {format.Build}, got {cards.DataBuild ?? "unknown"}.");
    var witchwood = cards.All.Where(c => c.Set == "GILNEAS" && c.Collectible && format.Allows(c)).ToList();
    if (witchwood.Count != 135 || witchwood.Any(c => !c.IsImplemented || c.IsAwaitingData))
        throw new InvalidDataException("Expected all 135 collectible Witchwood cards with behavior and printed data.");
    foreach (var id in new[] { "GIL_200t", "GIL_201t", "GIL_202t", "GIL_528t", "GIL_529t", "GIL_504h" })
        if (!cards.TryGet(id, out var dependency) || !dependency.IsImplemented || dependency.IsAwaitingData)
            throw new InvalidDataException($"Missing Witchwood variant/power: {id}");
    Console.WriteLine("OK Witchwood: all 135 collectible cards have behavior and data.");
    var decks = new List<PlayerSetup>();
    foreach (var recipe in recipes.Decks)
    {
        var setup = new PlayerSetup { Name = recipe.Name, Hero = cards.Get(recipe.Hero),
            Deck = recipe.Cards.SelectMany(c => Enumerable.Repeat(cards.Get(c.Id), c.Count)).ToList() };
        var errors = DeckRules.Validate(setup.Hero, setup.Deck, format).ToList();
        if (recipe.Parity is { } parity)
        {
            var remainder = parity switch { "odd" => 1, "even" => 0, _ => throw new InvalidDataException($"Unknown parity: {parity}") };
            if (setup.Deck.Any(c => c.Cost % 2 != remainder)) errors.Add("Printed costs do not match the recipe parity.");
        }
        foreach (var id in recipe.Required)
            if (!cards.TryGet(id, out var needed) || !needed.IsImplemented || needed.IsAwaitingData)
                errors.Add($"Required token/power/variant is not ready: {id}");
        if (setup.Hero.DbfId is null || setup.Deck.Any(c => c.DbfId is null)) errors.Add("Missing dbfIds for deck-code export.");
        if (errors.Count != 0) throw new InvalidDataException($"{recipe.Id}: {string.Join("; ", errors)}");
        var code = DeckCode.FromSetup(setup);
        var roundTrip = DeckCode.ToPlayerSetup(code, cards, recipe.Name);
        if (roundTrip.Hero.Id != setup.Hero.Id || !roundTrip.Deck.Select(c => c.Id).Order().SequenceEqual(setup.Deck.Select(c => c.Id).Order()))
            throw new InvalidDataException($"{recipe.Id}: deck-code round trip changed the deck.");
        decks.Add(setup);
        Console.WriteLine($"OK {recipe.Id}: {setup.Deck.Count} legal cards; required tokens/powers/variants loaded.");
        Console.WriteLine(code);
    }

    var completed = 0;
    foreach (var first in decks)
    foreach (var second in decks)
    for (var repeat = 0; repeat < repeats; repeat++)
    {
        var seed = completed;
        using var session = new GameSession(new GameSetup { First = first, Second = second, Cards = cards, Format = format, Seed = (ulong)seed },
            new SessionOptions { Bots = new Dictionary<int, IBot> { [0] = new SimpleBot(seed), [1] = new SimpleBot(seed + 100) }, BotDelay = TimeSpan.Zero });
        session.Start();
        var over = false;
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            var update = session.WaitForUpdate(TimeSpan.FromSeconds(1));
            if (update is SessionCrashed crash) throw new InvalidOperationException(crash.Error);
            if (update is CommandFailed failed && failed.Error.StartsWith("Engine", StringComparison.Ordinal))
                throw new InvalidOperationException(failed.Error);
            if (update is null) continue;
            if (update.Views[0].Phase == GamePhase.Over) { over = true; break; }
            if (update.Views[0].Turn > 120) break;
        }
        if (!over) throw new TimeoutException($"Stuck match: seed {seed}, {first.Name} vs {second.Name}");
        completed++;
        Console.WriteLine($"OK game {seed}: {first.Name} vs {second.Name}");
    }
    Console.WriteLine($"Verified {decks.Count} recipes; completed {completed} bot games. Format: {format.Id}.");
    return 0;
}
catch (Exception error) when (error is IOException or InvalidDataException or CardDataException or ArgumentException or InvalidOperationException or FormatException or JsonException or KeyNotFoundException or TimeoutException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

internal sealed record Recipes(string Format, IReadOnlyList<Recipe> Decks);
internal sealed record Recipe(string Id, string Name, string Hero, string? Parity, IReadOnlyList<RecipeCard> Cards, IReadOnlyList<string> Required);
internal sealed record RecipeCard(string Id, int Count);
