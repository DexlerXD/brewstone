using BrewStone.Engine;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Events;
using BrewStone.Engine.Hosting;
using BrewStone.Net;
using System.Text.Json;

// Real-data local and TCP acceptance of the three historical Boomsday starter recipes.
if (args.Length < 2) { Console.Error.WriteLine("Usage: BoomsdayAcceptance <converted data.json> <format-id> [--network]"); return 2; }
var format = GameFormat.Get(args[1]);
if (format.Id is not ("standard-boomsday-release" or "standard-boomsday-final")) throw new ArgumentException("Choose a Boomsday format.");
var cards = CardDatabase.ForFormat(format).WithCardData(("data.json", File.ReadAllText(args[0]))).Database;
FormatCardData.Validate(cards, format);
var manifestPath = Path.Combine(AppContext.BaseDirectory, "boomsday-decks.json");
using var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
foreach (var recipe in manifest.RootElement.GetProperty("decks").EnumerateArray())
{
    var key = recipe.GetProperty("id").GetString()!;
    if (DeckSource.BoomsdayRecipes[key] != recipe.GetProperty("code").GetString())
        throw new InvalidDataException($"Recipe code drift: {key}");
    var expected = recipe.GetProperty("cards").EnumerateArray()
        .SelectMany(c => Enumerable.Repeat(c.GetProperty("id").GetString()!, c.GetProperty("count").GetInt32())).Order();
    var setup = new DeckSource(key).Build(cards, key, format, 0);
    if (setup.Hero.Id != recipe.GetProperty("hero").GetString() || !expected.SequenceEqual(setup.Deck.Select(c => c.Id).Order()))
        throw new InvalidDataException($"Recipe list drift: {key}");
    foreach (var required in recipe.GetProperty("required").EnumerateArray())
        if (cards.Get(required.GetString()!) is not { IsImplemented: true, IsAwaitingData: false })
            throw new InvalidDataException($"Missing recipe dependency: {required}");
}
var recipes = DeckSource.BoomsdayRecipes.Keys.ToList();
var decks = recipes.Select(key =>
{
    var setup = new DeckSource(key).Build(cards, key, format, 0);
    var errors = DeckRules.Validate(setup.Hero, setup.Deck, format);
    if (errors.Count > 0) throw new InvalidDataException($"{key}: {string.Join("; ", errors)}");
    var code = DeckCode.FromSetup(setup); var roundTrip = DeckCode.ToPlayerSetup(code, cards, key);
    if (!roundTrip.Deck.Select(c => c.Id).Order().SequenceEqual(setup.Deck.Select(c => c.Id).Order()))
        throw new InvalidDataException("Deck code changed a recipe.");
    Console.WriteLine($"OK {key}: 30 legal cards; {code}");
    return setup;
}).ToList();
if (cards.Get("BOT_270").Cost != (format.Id.EndsWith("release") ? 5 : 7)
    || cards.Get("NEW1_012").Cost != (format.Id.EndsWith("release") ? 1 : 2))
    throw new InvalidDataException("The card data has the wrong historical balance.");
if (!args.Contains("--network"))
{
    var completed = 0;
    foreach (var first in decks)
    foreach (var second in decks)
    for (var repeat = 0; repeat < 2; repeat++)
    {
        var seed = completed;
        using var session = new GameSession(new GameSetup { First = first, Second = second, Cards = cards, Format = format, Seed = (ulong)seed },
            new SessionOptions { Bots = new Dictionary<int, IBot> { [0] = new SimpleBot(seed), [1] = new SimpleBot(seed + 100) }, BotDelay = TimeSpan.Zero });
        session.Start(); var over = false; var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            var update = session.WaitForUpdate(TimeSpan.FromSeconds(1));
            if (update is SessionCrashed crash) throw new InvalidOperationException(crash.Error);
            if (update is CommandFailed failed && failed.Error.StartsWith("Engine", StringComparison.Ordinal)) throw new InvalidOperationException(failed.Error);
            if (update?.Views[0].Phase == GamePhase.Over) { over = true; break; }
            if (update?.Views[0].Turn > 120) break;
        }
        if (!over) throw new TimeoutException($"Stuck local match {seed}: {first.Name} vs {second.Name}");
        completed++; Console.WriteLine($"OK local {seed}: {first.Name} vs {second.Name}");
    }
    Console.WriteLine($"Completed {completed} local games in {format.Id}."); return 0;
}
foreach (var first in recipes)
foreach (var second in recipes)
{
    using var server = new MatchServer(new MatchServerOptions { Cards = cards, Format = format, Port = 0 }); server.Start();
    using var a = await MatchClient.ConnectAsync("127.0.0.1", server.Port, "A");
    var readyDeadline = DateTime.UtcNow.AddSeconds(10);
    while (a.Seat is null && DateTime.UtcNow < readyDeadline) { a.Poll(); await Task.Delay(2); }
    using var b = await MatchClient.ConnectAsync("127.0.0.1", server.Port, "B");
    var clients = new[] { a, b }; var views = new GameView?[2]; var mulligans = new bool[2];
    var reveals = new int[2]; var turn = -1; var tried = new HashSet<string>();
    int? pending = null; var done = false; var chosen = false; var ready = false;
    var lastReport = DateTime.UtcNow;
    var pauseUntil = DateTime.UtcNow; var deadline = DateTime.UtcNow.AddSeconds(90);
    while (!done && DateTime.UtcNow < deadline)
    {
        for (var i = 0; i < 2; i++)
        {
            var client = clients[i]; client.Poll();
            if (client.DisconnectReason is { } reason) throw new Exception(reason);
            while (client.TryGetUpdate(out var update))
            {
                if (update is SessionCrashed crash) throw new Exception(crash.Error);
                if (update is CommandFailed failed)
                {
                    if (failed.Error.StartsWith("Engine")) throw new Exception(failed.Error);

                    if (pending == i) pending = null;
                }
                views[i] = update.Views[0];
                if (views[i]!.Opponent.Hand.Any(c => c.Card is not null)) throw new Exception("Opponent hand leaked.");
                if (update is PromptUpdate prompt)
                    foreach (var own in prompt.All.Where(p => p.Player == client.Match!.You))
                        if (own is MulliganPrompt && !mulligans[i]) { if (views[i]!.Me.HeroPower.Cost != 2) throw new Exception("Starting power revealed before mulligan."); mulligans[i] = true; client.Send(new MulliganAnswer(Array.Empty<int>()) { Player = i }); }
                        else if (own is ChoicePrompt) client.Send(new ChoiceAnswer(0) { Player = i });
                if (update is EventsUpdate events)
                {
                    foreach (var change in events.Events.OfType<StartingHeroPowerChanged>())
                    {
                        if (change.BeforeCost != 2 || change.AfterCost != (change.SourceCardId == "GIL_692" ? 1 : 2)
                            || string.IsNullOrEmpty(client.CardName(change.SourceCardId))) throw new Exception("Invalid public starting-power presentation.");
                        reveals[i]++;
                    }
                    if (pending == i) pending = null;
                    pauseUntil = DateTime.UtcNow.AddMilliseconds(8);
                }
            }
        }
        done = views.All(v => v?.Phase == GamePhase.Over);
        if (!chosen && clients.All(c => c.Seat is not null)) { a.ChooseDeck(new DeckSource(first)); b.ChooseDeck(new DeckSource(second)); chosen = true; }
        if (chosen && !ready && a.Lobby?.Seats[0].HeroClass is not null && b.Lobby?.Seats[1].HeroClass is not null) { a.SetReady(true); b.SetReady(true); ready = true; }
        if (!done && pending is null && DateTime.UtcNow >= pauseUntil)
        {
            var latestTurn = views.Max(v => v?.Turn ?? 0);
            var view = views.FirstOrDefault(v => v is { Turn: > 0, IsMyTurn: true, Phase: not GamePhase.Over } && v.Turn == latestTurn);
            if (view is not null)
            {
                if (turn != view.Turn) { turn = view.Turn; tried.Clear(); }
                var player = view.Viewer;
                Command command = new EndTurnCommand { Player = player };
                foreach (var card in view.Me.Hand.Where(c => c.Playable).OrderByDescending(c => c.Cost))
                {
                    if (!tried.Add($"card:{card.Id}")) continue;
                    var option = card.Options.Select((o, n) => (o, n)).FirstOrDefault(p => p.o.Playable);
                    var targeting = option.o?.Targeting ?? card.Targeting;
                    command = new PlayCardCommand(card.Id, Target(targeting), Option: option.o is null ? null : option.n) { Player = player }; break;
                }
                if (command is EndTurnCommand)
                    foreach (var attacker in view.Me.Board.Cast<CharacterView>().Append(view.Me.Hero).Where(c => c.CanAttack && c.AttackTargets.Count > 0))
                    {
                        if (!tried.Add($"attack:{attacker.Id}")) continue;
                        command = new AttackCommand(attacker.Id, attacker.AttackTargets.Contains(view.Opponent.Hero.Id) ? view.Opponent.Hero.Id : attacker.AttackTargets[0]) { Player = player }; break;
                    }
                if (command is EndTurnCommand && view.Me.HeroPower.Usable && tried.Add("power")) command = new HeroPowerCommand(Target(view.Me.HeroPower.Targeting)) { Player = player };
                var seat = Array.FindIndex(clients, c => c.Match?.You == player);
                clients[seat].Send(command); pending = seat;
            }
        }
        if ((DateTime.UtcNow - lastReport).TotalSeconds >= 5)
        {
            Console.WriteLine($"progress {first}/{second} ready={ready} pending={pending} views={views[0]?.Turn}/{views[0]?.CurrentPlayer}/{views[0]?.Viewer}, {views[1]?.Turn}/{views[1]?.CurrentPlayer}/{views[1]?.Viewer}");
            lastReport = DateTime.UtcNow;
        }
        await Task.Delay(2);
    }
    if (!done) throw new Exception($"TCP match timed out: {first} vs {second}");
    if (clients.Any(c => c.Match is not { } match || match.FormatId != format.Id || match.Build != format.Build))
        throw new Exception("Clients disagree on the historical snapshot.");
    if (views[0]!.Winner != views[1]!.Winner || views[0]!.Turn != views[1]!.Turn)
        throw new Exception("Clients disagree on the game result.");
    var expectedReveals = 0;
    if (reveals.Any(n => n != expectedReveals) || mulligans.Any(m => !m)) throw new Exception("Missing or spurious starting presentation.");
    Console.WriteLine($"OK TCP: {first} vs {second}; starting reveals {reveals[0]}/{reveals[1]}; mulligans {mulligans[0]}/{mulligans[1]}");
}
Console.WriteLine($"All {recipes.Count * recipes.Count} TCP matches completed in {format.Id}.");
return 0;
static int? Target(Targeting targeting) => targeting.TakesTarget && targeting.Targets.Count > 0 ? targeting.Targets[0] : null;
