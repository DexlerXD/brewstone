using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Tests;

namespace BrewStone.Net.Tests;

/// <summary>A server that offers several formats: players choose one in the lobby.</summary>
public sealed class FormatTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static readonly GameFormat Open = GameFormat.Parse(
        """{ "id": "open", "name": "Open", "patch": "10.0.0.22611", "build": "22611" }""");

    // Allows no card of the test set, so every deck becomes illegal.
    private static readonly GameFormat Closed = GameFormat.Parse(
        """{ "id": "closed", "name": "Closed", "patch": "10.0.0.22611", "build": "22611", "sets": ["NOPE"] }""");

    private static readonly CardDatabase Cards = TestCards.Database.With(("coin.json",
        """{ "set": "TEST", "cards": [ { "id": "GAME_005", "name": "Coin", "type": "spell", "cost": 0, "collectible": false, "effects": [ { "do": "gainMana", "amount": 1 } ] } ] }"""));

    private readonly MatchServer _server;
    private readonly List<MatchClient> _clients = new();
    private readonly List<string> _log = new();

    public FormatTests()
    {
        _server = new MatchServer(new MatchServerOptions
        {
            Formats = new[] { new ServerFormat(Open, Cards), new ServerFormat(Closed, Cards), new ServerFormat(null, Cards) },
            Port = 0,
            Log = line => { lock (_log) _log.Add(line); },
        });
        _server.Start();
    }

    public void Dispose()
    {
        foreach (var client in _clients)
            client.Dispose();
        _server.Dispose();
    }

    private MatchClient Connect(string name)
    {
        var client = MatchClient.ConnectAsync("127.0.0.1", _server.Port, name).GetAwaiter().GetResult();
        _clients.Add(client);
        WaitUntil(() => client.Seat is not null && client.Lobby is not null, $"{name} welcomed");
        return client;
    }

    private void WaitUntil(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (DateTime.UtcNow < deadline)
        {
            foreach (var client in _clients)
                client.Poll();
            if (condition())
                return;
            Thread.Sleep(5);
        }

        throw new TimeoutException($"Timed out waiting for: {what}. Server log:\n{string.Join("\n", _log)}");
    }

    private List<string> Notices(MatchClient client)
    {
        var notices = new List<string>();
        while (client.TryGetNotice(out var notice))
            notices.Add(notice);
        return notices;
    }

    [Fact]
    public void The_lobby_lists_the_formats_and_starts_with_the_first()
    {
        var alice = Connect("Alice");

        Assert.Equal("open", alice.Lobby!.FormatId);
        Assert.Equal("Open", alice.Lobby.FormatName);
        Assert.Equal(new[] { "open", "closed", "none" }, alice.Lobby.Formats!.Select(f => f.Id));
        Assert.Equal("22611", alice.Lobby.Formats![0].Build);
    }

    [Fact]
    public void Choosing_a_format_checks_both_decks_again_and_unreadies()
    {
        var alice = Connect("Alice");
        var bob = Connect("Bob");
        alice.ChooseDeck(new DeckSource("random-Mage"));
        bob.ChooseDeck(new DeckSource("random-Warlock"));
        WaitUntil(() => alice.Lobby!.Seats.All(s => s.DeckChosen) && alice.Lobby.Seats[0].HeroClass is not null, "decks");
        alice.SetReady(true);
        WaitUntil(() => bob.Lobby!.Seats[0].Ready, "Alice ready");

        bob.ChooseFormat("closed");
        WaitUntil(() => alice.Lobby!.FormatId == "closed" && bob.Lobby!.FormatId == "closed", "format changed");

        Assert.False(alice.Lobby!.Seats[0].Ready);
        Assert.NotEmpty(alice.Lobby.Seats[0].DeckProblems);
        Assert.NotEmpty(bob.Lobby!.Seats[1].DeckProblems);
        WaitUntil(() => Notices(alice).Any(n => n.Contains("Bob выбрал формат: Closed")), "notice");

        // Revalidation must actually prevent starting, not just display a warning.
        alice.SetReady(true);
        bob.SetReady(true);
        var aliceRefused = false;
        var bobRefused = false;
        WaitUntil(() =>
        {
            aliceRefused |= Notices(alice).Any(n => n.Contains("Сначала выберите колоду"));
            bobRefused |= Notices(bob).Any(n => n.Contains("Сначала выберите колоду"));
            return aliceRefused && bobRefused;
        }, "illegal decks refused");
        Assert.All(alice.Lobby.Seats, s => Assert.False(s.Ready));
        Assert.Null(alice.Match);
        Assert.Null(bob.Match);

        alice.ChooseFormat("open");
        WaitUntil(() => alice.Lobby!.FormatId == "open" && bob.Lobby!.FormatId == "open"
            && alice.Lobby.Seats[0].DeckProblems.Count == 0 && bob.Lobby.Seats[1].DeckProblems.Count == 0, "back to open");
        alice.SetReady(true);
        bob.SetReady(true);
        WaitUntil(() => alice.Match is not null && bob.Match is not null, "match after restoring legal format");
        Assert.Equal("open", alice.Match!.FormatId);
        Assert.Equal("open", bob.Match!.FormatId);
    }

    [Fact]
    public void An_unknown_format_is_refused()
    {
        var alice = Connect("Alice");

        alice.ChooseFormat("nope");

        WaitUntil(() => Notices(alice).Any(n => n.Contains("нет формата «nope»")), "notice");
        Assert.Equal("open", alice.Lobby!.FormatId);
    }

    [Fact]
    public void The_game_tells_its_format_and_build_and_the_format_is_fixed_during_it()
    {
        var alice = Connect("Alice");
        var bob = Connect("Bob");
        alice.ChooseFormat("none");
        WaitUntil(() => alice.Lobby!.FormatId == "none", "format");
        alice.ChooseDeck(new DeckSource("random-Mage"));
        bob.ChooseDeck(new DeckSource("random-Warlock"));
        WaitUntil(() => alice.Lobby!.Seats.All(s => s.DeckChosen) && alice.Lobby.Seats[0].HeroClass is not null
                        && bob.Lobby!.Seats[1].HeroClass is not null, "decks");
        alice.SetReady(true);
        bob.SetReady(true);
        WaitUntil(() => alice.Match is not null && bob.Match is not null, "match start");

        Assert.Equal("none", alice.Match!.FormatId);
        Assert.Null(alice.Match.Build); // test cards have no data build

        bob.ChooseFormat("open");
        WaitUntil(() => Notices(bob).Any(n => n.Contains("только в лобби")), "refusal");
        Assert.Equal("none", _server.Format.Id);
    }

    [Fact]
    public void Cards_that_dont_fit_their_format_are_refused_at_start()
    {
        var later = GameFormat.Parse("""{ "id": "later", "name": "Later", "patch": "10.4.0.23576", "build": "23576" }""");

        var error = Assert.Throws<ArgumentException>(() => new MatchServer(new MatchServerOptions
        {
            Formats = new[] { new ServerFormat(later, CardDatabase.Default) },
            Port = 0,
        }));

        Assert.Contains("loaded for patch 10.0.0.22611", error.Message);
    }
}
