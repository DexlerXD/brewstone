using BrewStone.Engine;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Cards.Import;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Events;
using BrewStone.Engine.Hosting;
using BrewStone.Engine.Tests;

namespace BrewStone.Net.Tests;

/// <summary>A real server and two clients talking over loopback TCP.</summary>
public sealed class NetworkTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly MatchServer _server;
    private readonly List<MatchClient> _clients = new();
    private readonly List<string> _log = new();

    public NetworkTests()
    {
        _server = new MatchServer(new MatchServerOptions
        {
            Cards = TestCards.Database.With(("coin.json", """
                { "set": "TEST", "cards": [
                  { "id": "GAME_005", "name": "Coin", "type": "spell", "cost": 0, "collectible": false, "effects": [ { "do": "gainMana", "amount": 1 } ] },
                  { "id": "N_ECHO_RUNNER", "name": "Echo runner", "type": "minion", "cost": 1, "attack": 2, "health": 4,
                    "collectible": false, "keywords": ["rush", "echo"] },
                  { "id": "N_HOST", "name": "Host", "type": "minion", "attack": 2, "health": 4,
                    "collectible": false, "race": "mechanical" },
                  { "id": "N_ATTACHMENT", "name": "Attachment", "type": "minion", "cost": 1, "attack": 3, "health": 2,
                    "collectible": false, "race": "mechanical", "keywords": ["magnetic", "taunt"] }
                ] }
                """)),
            Port = 0,
            AllowCheats = true,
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

    /// <summary>Connects and waits for the welcome, so seats go in connection order.</summary>
    private MatchClient Connect(string name, MatchServer? server = null)
    {
        var client = MatchClient.ConnectAsync("127.0.0.1", (server ?? _server).Port, name).GetAwaiter().GetResult();
        _clients.Add(client);
        WaitUntil(() => client.Seat is not null || client.DisconnectReason is not null, $"{name} welcomed");
        return client;
    }

    /// <summary>Polls the clients until the condition holds.</summary>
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

    /// <summary>Reads updates from a client until one matches.</summary>
    private T NextUpdate<T>(MatchClient client, Func<T, bool>? match = null) where T : SessionUpdate
    {
        T? found = null;
        WaitUntil(() =>
        {
            while (found is null && client.TryGetUpdate(out var update))
            {
                if (update is SessionCrashed crash)
                    throw new InvalidOperationException(crash.Error);
                if (update is T wanted && (match is null || match(wanted)))
                    found = wanted;
            }

            return found is not null;
        }, typeof(T).Name);
        return found!;
    }

    private (MatchClient Alice, MatchClient Bob) StartMatch()
    {
        var alice = Connect("Alice");
        var bob = Connect("Bob");
        WaitUntil(() => alice.Seat is not null && bob.Seat is not null, "welcome");

        alice.ChooseDeck(new DeckSource("random-Mage"));
        bob.ChooseDeck(new DeckSource("random-Warlock"));
        WaitUntil(() => alice.Lobby?.Seats[0].HeroClass is not null && bob.Lobby?.Seats[1].HeroClass is not null, "decks");
        alice.SetReady(true);
        bob.SetReady(true);
        WaitUntil(() => alice.Match is not null && bob.Match is not null, "match start");
        return (alice, bob);
    }

    private void FinishMulligans(MatchClient alice, MatchClient bob)
    {
        foreach (var _ in new[] { 0, 1 })
        {
            foreach (var client in new[] { alice, bob })
            {
                var prompt = NextUpdate<PromptUpdate>(client);
                if (prompt.Prompt.Player == client.Match!.You)
                    client.Send(new MulliganAnswer(Array.Empty<int>()) { Player = 99 });
            }
        }
    }

    [Theory]
    [InlineData("standard-boomsday-release")]
    [InlineData("standard-boomsday-final")]
    public void Whizbangs_one_card_deck_starts_a_network_game_with_matching_generated_heroes(string formatId)
    {
        var format = GameFormat.Get(formatId);
        var assembly = typeof(NetworkTests).Assembly;
        var resource = assembly.GetManifestResourceNames().Single(n => n.EndsWith($"BoomsdayBatch{format.Build}.json"));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        var data = HearthstoneJsonConverter.Convert(new StreamReader(stream).ReadToEnd(), build: format.Build!);
        var cards = CardDatabase.ForFormat(format).WithCardData(("fixture.json", data.Json)).Database;
        using var server = new MatchServer(new MatchServerOptions
        {
            Formats = new[] { new ServerFormat(format, cards) }, Port = 0,
            Log = line => { lock (_log) _log.Add(line); },
        });
        server.Start(); var alice = Connect("Alice", server); var bob = Connect("Bob", server);
        var code = DeckCode.FromSetup(new PlayerSetup
        {
            Name = "Whizbang", Hero = cards.Get("HERO_08"), Deck = new[] { cards.Get("BOT_914") },
        });
        foreach (var client in new[] { alice, bob }) client.ChooseDeck(new DeckSource(DeckSource.CodeKey, code));
        WaitUntil(() => alice.Lobby?.Seats.All(s => s.DeckChosen) == true, "Whizbang decks selected");
        Assert.All(alice.Lobby!.Seats, s => Assert.Empty(s.DeckProblems));
        alice.SetReady(true); bob.SetReady(true);
        WaitUntil(() => alice.Match is not null && bob.Match is not null, "Whizbang match start");
        FinishMulligans(alice, bob);
        var a = NextUpdate<EventsUpdate>(alice, u => u.Events.OfType<TurnStarted>().Any()).Views.Single();
        var b = NextUpdate<EventsUpdate>(bob, u => u.Events.OfType<TurnStarted>().Any()).Views.Single();
        Assert.Equal(a.Players.Select(p => p.Hero.Card.Id), b.Players.Select(p => p.Hero.Card.Id));
        Assert.All(a.Players, p => { Assert.StartsWith("HERO_", p.Hero.Card.Id); Assert.True(p.DeckCount > 20); });
        Assert.DoesNotContain(a.Me.Hand, c => c.Card?.Id == "BOT_914");
        Assert.DoesNotContain(b.Me.Hand, c => c.Card?.Id == "BOT_914");
    }

    private static ServerFormat SnapshotFixture(GameFormat format, int cost)
    {
        var stock = string.Join(',', Enumerable.Range(1, 15).Select(i =>
            $$"""{ "id": "N_STOCK_{{i}}", "name": "Stock {{i}}", "type": "minion", "cost": 1, "attack": 1, "health": 2 }"""));
        var cards = CardDatabase.ForFormat(format).With(("fixtures.json", $$"""
            { "set": "CORE", "cards": [
              {{stock}},
              { "id": "N_HERO", "name": "Pilot", "type": "hero", "class": "mage", "health": 30,
                "collectible": false, "heroPower": "N_POWER" },
              { "id": "N_POWER", "name": "Brace", "type": "heroPower", "cost": 2, "collectible": false,
                "effects": [ { "do": "gainArmor", "amount": 1 } ] },
              { "id": "N_SNAPSHOT_PROBE", "name": "Probe", "type": "spell", "collectible": false,
                "effects": [ { "do": "gainArmor", "amount": 1 } ],
                "versions": [ { "patch": "12.2", "effects": [ { "do": "gainArmor", "amount": 2 } ] } ] }
            ] }
            """)).WithCardData(("build.json", $$"""
            { "build": "{{format.Build}}", "set": "CORE", "cards": [
              { "id": "GAME_005", "name": "Turn token", "type": "spell", "cost": 0, "collectible": false },
              { "id": "N_SNAPSHOT_PROBE", "name": "Probe", "type": "spell", "cost": {{cost}}, "collectible": false }
            ] }
            """)).Database;
        return new ServerFormat(format, cards);
    }

    [Theory]
    [InlineData("standard-boomsday-release", "25770", 1)]
    [InlineData("standard-boomsday-final", "27358", 2)]
    public void Changing_boomsday_snapshots_switches_the_build_and_the_match_effects(
        string selectedId, string build, int expected)
    {
        var release = SnapshotFixture(GameFormat.Get("standard-boomsday-release"), 1);
        var final = SnapshotFixture(GameFormat.Get("standard-boomsday-final"), 2);
        var formats = selectedId == release.Id ? new[] { final, release } : new[] { release, final };
        var otherId = formats[0].Id;
        using var server = new MatchServer(new MatchServerOptions
        {
            Formats = formats,
            Port = 0,
            AllowCheats = true,
            Log = line => { lock (_log) _log.Add(line); },
        });
        server.Start();
        var alice = Connect("Alice", server);
        var bob = Connect("Bob", server);
        WaitUntil(() => alice.Lobby?.FormatId == otherId && bob.Lobby?.FormatId == otherId, "initial snapshot");
        alice.ChooseDeck(new DeckSource("random-Mage"));
        bob.ChooseDeck(new DeckSource("random-Mage"));
        WaitUntil(() => alice.Lobby?.Seats[0].HeroClass == CardClass.Mage && bob.Lobby?.Seats[1].HeroClass == CardClass.Mage,
            "decks from initial snapshot");
        alice.SetReady(true);
        WaitUntil(() => bob.Lobby!.Seats[0].Ready, "Alice ready");

        bob.ChooseFormat(selectedId);
        WaitUntil(() => alice.Lobby!.FormatId == selectedId && bob.Lobby!.FormatId == selectedId, "snapshot change");
        Assert.Equal(build, alice.Lobby!.Formats!.Single(f => f.Id == selectedId).Build);
        Assert.All(alice.Lobby.Seats, seat => Assert.False(seat.Ready));
        Assert.Empty(alice.Lobby.Seats[0].DeckProblems);
        Assert.Empty(bob.Lobby!.Seats[1].DeckProblems);
        alice.SetReady(true);
        bob.SetReady(true);
        WaitUntil(() => alice.Match is not null && bob.Match is not null, "match start");
        Assert.All(new[] { alice, bob }, client =>
        {
            Assert.Equal(selectedId, client.Match!.FormatId);
            Assert.Equal(build, client.Match.Build);
        });

        FinishMulligans(alice, bob);
        var first = alice.Match!.You == 0 ? alice : bob;
        var second = first == alice ? bob : alice;
        NextUpdate<EventsUpdate>(first, u => u.Events.OfType<TurnStarted>().Any());
        first.Send(new DebugCommand(DebugAction.FillMana) { Player = 0 });
        NextUpdate<EventsUpdate>(first);
        first.Send(new DebugCommand(DebugAction.AddToHand, "N_SNAPSHOT_PROBE") { Player = 0 });
        var probe = NextUpdate<EventsUpdate>(first).Views.Single().Me.Hand.Single(c => c.Card?.Id == "N_SNAPSHOT_PROBE");
        Assert.Equal(expected, probe.Cost);

        first.Send(new PlayCardCommand(probe.Id) { Player = 0 });
        var played = NextUpdate<EventsUpdate>(first, u => u.Events.OfType<CardPlayed>().Any());
        Assert.Equal(expected, played.Views.Single().Me.Hero.Armor);
        Assert.Equal(10 - expected, played.Views.Single().Me.Mana);
        var observed = NextUpdate<EventsUpdate>(second, u => u.Events.OfType<CardPlayed>().Any());
        Assert.Equal(expected, observed.Views.Single().Opponent.Hero.Armor);
    }

    [Fact]
    public void Rush_targets_and_echo_expiration_survive_the_network_round_trip()
    {
        var (alice, bob) = StartMatch();
        FinishMulligans(alice, bob);
        var first = alice.Match!.You == 0 ? alice : bob;
        var second = first == alice ? bob : alice;
        NextUpdate<EventsUpdate>(first, u => u.Events.OfType<TurnStarted>().Any());
        first.Send(new DebugCommand(DebugAction.FillMana) { Player = 0 });
        NextUpdate<EventsUpdate>(first);
        first.Send(new DebugCommand(DebugAction.Summon, "T_BRUTE", TargetPlayer: 1) { Player = 0 });
        var target = NextUpdate<EventsUpdate>(first).Views.Single().Opponent.Board.Single();
        first.Send(new DebugCommand(DebugAction.AddToHand, "N_ECHO_RUNNER") { Player = 0 });
        var card = NextUpdate<EventsUpdate>(first).Views.Single().Me.Hand.Single(c => c.Card?.Id == "N_ECHO_RUNNER");
        first.Send(new PlayCardCommand(card.Id) { Player = 0 });
        var played = NextUpdate<EventsUpdate>(first, u => u.Events.OfType<CardPlayed>().Any());
        var minion = played.Views.Single().Me.Board.Single();
        Assert.True(minion.CanAttack);
        Assert.False(minion.Sleeping);
        Assert.Equal(Keyword.Rush | Keyword.Echo, minion.Keywords);
        Assert.Equal(new[] { target.Id }, minion.AttackTargets);
        var echo = played.Views.Single().Me.Hand.Single(c => c.Card?.Id == "N_ECHO_RUNNER");
        Assert.NotEqual(card.Id, echo.Id);

        var hidden = NextUpdate<EventsUpdate>(second, u => u.Events.OfType<CardPlayed>().Any());
        Assert.All(hidden.Views.Single().Opponent.Hand, c => Assert.Null(c.Card));
        first.Send(new EndTurnCommand { Player = 0 });
        var ended = NextUpdate<EventsUpdate>(first, u => u.Events.OfType<CardExpired>().Any());
        Assert.DoesNotContain(ended.Views.Single().Me.Hand, c => c.Card?.Id == "N_ECHO_RUNNER");
    }

    [Fact]
    public void Magnetic_target_choice_and_fusion_survive_the_network_round_trip()
    {
        var (alice, bob) = StartMatch();
        FinishMulligans(alice, bob);
        var first = alice.Match!.You == 0 ? alice : bob;
        var second = first == alice ? bob : alice;
        NextUpdate<EventsUpdate>(first, u => u.Events.OfType<TurnStarted>().Any());
        first.Send(new DebugCommand(DebugAction.Summon, "N_HOST") { Player = 0 });
        var host = Assert.Single(NextUpdate<EventsUpdate>(first).Views.Single().Me.Board);
        first.Send(new DebugCommand(DebugAction.Summon, "N_HOST") { Player = 0 });
        var otherHost = NextUpdate<EventsUpdate>(first).Views.Single().Me.Board[1];
        first.Send(new DebugCommand(DebugAction.AddToHand, "N_ATTACHMENT") { Player = 0 });
        var card = NextUpdate<EventsUpdate>(first).Views.Single().Me.Hand.Single(c => c.Card?.Id == "N_ATTACHMENT");
        Assert.Equal(new[] { host.Id, otherHost.Id }, card.MagneticTargets);

        first.Send(new PlayCardCommand(card.Id, Position: 0) { Player = 0, Magnetize = true });

        var ours = NextUpdate<EventsUpdate>(first, u => u.Events.OfType<MinionMagnetized>().Any());
        var theirs = NextUpdate<EventsUpdate>(second, u => u.Events.OfType<MinionMagnetized>().Any());
        var fusion = Assert.Single(ours.Events.OfType<MinionMagnetized>());
        Assert.Equal(card.Id, fusion.MagneticCardId);
        Assert.Equal(host.Id, fusion.TargetMinionId);
        var board = ours.Views.Single().Me.Board;
        Assert.Equal(new[] { host.Id, otherHost.Id }, board.Select(m => m.Id));
        var merged = board[0];
        Assert.Equal(5, merged.Attack);
        Assert.Equal(6, merged.Health);
        Assert.True(merged.Keywords.HasFlag(Keyword.Taunt));
        var remoteHost = theirs.Views.Single().Opponent.Board[0];
        Assert.Equal(host.Id, remoteHost.Id);
        Assert.Equal(merged.Attack, remoteHost.Attack);
        Assert.Equal(merged.Health, remoteHost.Health);
    }

    [Fact]
    public void Two_players_get_seats_and_see_each_other_in_the_lobby()
    {
        var alice = Connect("Alice");
        var bob = Connect("Alice");
        WaitUntil(() => bob.Lobby?.Seats.All(s => s.Connected) == true, "both seated");

        Assert.Equal(0, alice.Seat);
        Assert.Equal(1, bob.Seat);
        Assert.Equal("Alice (2)", bob.Name);
        Assert.Equal(new[] { "Alice", "Alice (2)" }, bob.Lobby!.Seats.Select(s => s.Name));
        Assert.False(bob.Lobby.InMatch);
    }

    [Fact]
    public void The_other_players_deck_is_hidden_by_default()
    {
        var alice = Connect("Alice");
        var bob = Connect("Bob");
        alice.ChooseDeck(new DeckSource("random-Mage"));
        bob.ChooseDeck(new DeckSource("random-Warlock"));
        WaitUntil(() => alice.Lobby?.Seats[1].DeckChosen == true && alice.Lobby.Seats[0].HeroClass is not null, "decks chosen");

        var lobby = alice.Lobby!;
        Assert.False(lobby.ShowDecks);
        Assert.Equal(CardClass.Mage, lobby.Seats[0].HeroClass);
        Assert.Equal(30, lobby.Seats[0].DeckCardIds!.Count);
        Assert.Null(lobby.Seats[1].Deck);
        Assert.Null(lobby.Seats[1].HeroClass);
        Assert.Null(lobby.Seats[1].DeckCardIds);
    }

    [Fact]
    public void With_open_decks_both_players_see_both_decks()
    {
        using var server = new MatchServer(new MatchServerOptions
        {
            Cards = TestCards.Database,
            Port = 0,
            ShowDecks = true,
        });
        server.Start();
        var alice = MatchClient.ConnectAsync("127.0.0.1", server.Port, "Alice").GetAwaiter().GetResult();
        _clients.Add(alice);
        WaitUntil(() => alice.Seat is not null, "alice welcomed");
        var bob = MatchClient.ConnectAsync("127.0.0.1", server.Port, "Bob").GetAwaiter().GetResult();
        _clients.Add(bob);
        WaitUntil(() => bob.Seat is not null, "bob welcomed");

        bob.ChooseDeck(new DeckSource("random-Warlock"));
        WaitUntil(() => alice.Lobby?.Seats[1].HeroClass is not null, "bob's deck visible");

        Assert.True(alice.Lobby!.ShowDecks);
        Assert.Equal(CardClass.Warlock, alice.Lobby.Seats[1].HeroClass);
        Assert.Equal(30, alice.Lobby.Seats[1].DeckCardIds!.Count);
    }

    [Fact]
    public void A_third_player_is_refused()
    {
        Connect("Alice");
        Connect("Bob");
        var carol = Connect("Carol");
        WaitUntil(() => carol.DisconnectReason is not null, "refusal");

        Assert.Contains("два игрока", carol.DisconnectReason);
    }

    [Fact]
    public void A_bad_deck_is_reported_and_blocks_ready()
    {
        var alice = Connect("Alice");
        WaitUntil(() => alice.Seat is not null, "welcome");

        alice.ChooseDeck(new DeckSource(DeckSource.CodeKey, "not a deck code"));
        WaitUntil(() => alice.Lobby?.Seats[0].DeckProblems.Count > 0, "deck problems");
        alice.SetReady(true);
        WaitUntil(() => alice.TryGetNotice(out _), "notice");

        Assert.False(alice.Lobby!.Seats[0].Ready);
    }

    [Fact]
    public void Each_player_sees_only_their_own_hand_and_mulligan()
    {
        var (alice, bob) = StartMatch();
        Assert.NotEqual(alice.Match!.You, bob.Match!.You);
        Assert.Equal(alice.Match.Names, bob.Match.Names);

        var first = alice.Match.You == 0 ? alice : bob;
        var second = first == alice ? bob : alice;

        // Both mulligans at once: each player sees their own cards, and only that the other is choosing.
        var firstUpdate = NextUpdate<PromptUpdate>(first);
        var own = Assert.IsType<MulliganPrompt>(firstUpdate.Prompt);
        Assert.Empty(Assert.IsType<MulliganPrompt>(Assert.Single(firstUpdate.Others)).CardIds);
        var theirsUpdate = NextUpdate<PromptUpdate>(second);
        var theirs = Assert.IsType<MulliganPrompt>(theirsUpdate.Prompt);
        Assert.Equal(3, own.CardIds.Count);
        Assert.Empty(theirs.CardIds);
        Assert.Equal(4, Assert.IsType<MulliganPrompt>(Assert.Single(theirsUpdate.Others)).CardIds.Count);

        var view = theirsUpdate.Views.Single();
        Assert.Equal(second.Match!.You, view.Viewer);
        Assert.All(view.Opponent.Hand, card => Assert.Null(card.Card));
        Assert.All(view.Me.Hand, card => Assert.NotNull(card.Card));
    }

    [Fact]
    public void The_opponents_draws_are_hidden_in_events()
    {
        var (alice, bob) = StartMatch();
        FinishMulligans(alice, bob);

        var update = NextUpdate<EventsUpdate>(alice, u => u.Events.OfType<TurnStarted>().Any());
        var draws = update.Events.OfType<CardDrawn>().ToList();
        Assert.NotEmpty(draws);
        Assert.All(draws.Where(d => d.PlayerIndex != alice.Match!.You), d => Assert.Equal("", d.CardDefinitionId));
        Assert.All(draws.Where(d => d.PlayerIndex == alice.Match!.You), d => Assert.NotEqual("", d.CardDefinitionId));
        Assert.All(draws.Where(d => d.PlayerIndex != alice.Match!.You), d => Assert.False(update.Names.ContainsKey(d.CardId)));
    }

    [Fact]
    public void Commands_count_as_the_sender_and_refusals_go_only_to_them()
    {
        var (alice, bob) = StartMatch();
        FinishMulligans(alice, bob);
        var first = alice.Match!.You == 0 ? alice : bob;
        var second = first == alice ? bob : alice;
        NextUpdate<EventsUpdate>(first, u => u.Events.OfType<TurnStarted>().Any());

        // Claiming to be the other player doesn't help: the server knows who sent it.
        second.Send(new EndTurnCommand { Player = 0 });
        Assert.Contains("not your turn", NextUpdate<CommandFailed>(second).Error);

        first.Send(new EndTurnCommand { Player = 1 });
        var turn = NextUpdate<EventsUpdate>(second, u => u.Events.OfType<TurnStarted>().Any());
        Assert.True(turn.Views.Single().IsMyTurn);

        // The first player never heard about the second player's failed command.
        while (first.TryGetUpdate(out var update))
            Assert.IsNotType<CommandFailed>(update);
    }

    [Fact]
    public void The_targeting_arrow_goes_to_the_other_player()
    {
        var (alice, bob) = StartMatch();
        var aim = new AimInfo(AimSource.Character, 12, 34, 100, 200, true);

        alice.SendAim(aim, heldCard: 7);
        WaitUntil(() =>
        {
            bob.Poll();
            return bob.OpponentAim == aim && bob.OpponentHeldCard == 7;
        }, "bob sees alice's arrow and the card she holds");
        alice.Poll();
        Assert.Null(alice.OpponentAim);

        alice.SendAim(null);
        WaitUntil(() =>
        {
            bob.Poll();
            return bob.OpponentAim is null && bob.OpponentHeldCard is null;
        }, "the arrow goes away");
    }

    [Fact]
    public void A_player_who_drops_out_gets_their_seat_and_game_back()
    {
        var (alice, bob) = StartMatch();
        var match = bob.Match!.Match;
        bob.Dispose();

        string? notice = null;
        WaitUntil(() => alice.TryGetNotice(out notice), "disconnect notice");
        Assert.Contains("отключился", notice);

        bob.ReconnectAsync().GetAwaiter().GetResult();
        WaitUntil(() => bob.IsConnected && bob.Lobby?.Seats.All(s => s.Connected) == true, "reconnect");
        Assert.Equal(match, bob.Match!.Match);
        var update = NextUpdate<SessionUpdate>(bob);
        Assert.Equal(bob.Match.You, update.Views.Single().Viewer);
    }

    [Fact]
    public void After_restarting_the_game_a_player_gets_back_in_by_name()
    {
        var (_, bob) = StartMatch();
        var you = bob.Match!.You;
        bob.Dispose();
        WaitUntil(() => _clients[0].Lobby?.Seats.Any(s => !s.Connected) == true, "bob gone");

        var newBob = Connect("Bob");
        Assert.Equal(1, newBob.Seat);
        WaitUntil(() => newBob.Match is not null, "back in the game");
        Assert.Equal(you, newBob.Match!.You);
    }

    [Fact]
    public void A_rematch_starts_when_both_ask()
    {
        var (alice, bob) = StartMatch();

        alice.AskRematch();
        WaitUntil(() => bob.TryGetNotice(out _), "rematch offer");
        Assert.Equal(1, bob.Match!.Match);

        bob.AskRematch();
        WaitUntil(() => alice.Match!.Match == 2 && bob.Match!.Match == 2, "second game");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Card_destruction_visibility_survives_json(bool reveal)
    {
        var update = new EventsUpdate(new GameEvent[] { new CardDestroyed(0, 7, "T_MOTE", true) { Reveal = reveal } }, new Dictionary<int, string>()) { Views = Array.Empty<GameView>() };
        var message = new MatchUpdate(update, new Dictionary<string, string>());
        var back = Assert.IsType<MatchUpdate>(NetJson.Deserialize(NetJson.Serialize(message)));
        Assert.Equal(reveal, Assert.IsType<CardDestroyed>(Assert.IsType<EventsUpdate>(back.Update).Events.Single()).Reveal);
    }

    [Fact]
    public void Repeated_battlecry_presentation_survives_json()
    {
        var repeat = new BattlecryRepeated(1, 42, "GIL_622", 17);
        var update = new EventsUpdate(new GameEvent[] { repeat }, new Dictionary<int, string>()) { Views = Array.Empty<GameView>() };
        var back = Assert.IsType<MatchUpdate>(NetJson.Deserialize(NetJson.Serialize(new MatchUpdate(update, new Dictionary<string, string>()))));
        Assert.Equal(repeat, Assert.IsType<BattlecryRepeated>(Assert.IsType<EventsUpdate>(back.Update).Events.Single()));
    }

    [Fact]
    public void Hand_aura_keywords_survive_json_only_in_the_owners_view()
    {
        var game = new Game(new GameSetup
        {
            First = new PlayerSetup { Name = "A", Hero = TestCards.MageHero, Deck = Enumerable.Repeat(TestCards.Mote, 20).ToList() },
            Second = new PlayerSetup { Name = "B", Hero = TestCards.WarlockHero, Deck = Enumerable.Repeat(TestCards.Mote, 20).ToList() },
            Cards = TestCards.Database, CoinId = TestCards.CoinId,
        });
        game.Start();
        game.Summon(game.Players[0], TestCards.Mote with { PlayerAuras = new[] { PlayerFlag.HandMinionsHaveEcho } });
        var update = new EventsUpdate(Array.Empty<GameEvent>(), new Dictionary<int, string>())
            { Views = new[] { GameView.Build(game, 0), GameView.Build(game, 1) } };
        var message = new MatchUpdate(update, new Dictionary<string, string>());
        var back = Assert.IsType<MatchUpdate>(NetJson.Deserialize(NetJson.Serialize(message)));
        Assert.All(back.Update.Views[0].Me.Hand, c => Assert.True(c.Keywords.HasFlag(Keyword.Echo)));
        Assert.All(back.Update.Views[1].Opponent.Hand, c => { Assert.Null(c.Card); Assert.Equal(Keyword.None, c.Keywords); });
    }

    [Fact]
    public void Messages_survive_the_trip_through_json()
    {
        var session = new GameSession(new GameSetup
        {
            First = TestDecks.Mage(),
            Second = TestDecks.Warlock(),
            Cards = TestCards.Database,
            CoinId = TestCards.CoinId,
        }, new SessionOptions { Bots = new Dictionary<int, IBot> { [0] = new SimpleBot(), [1] = new SimpleBot(1) }, BotDelay = TimeSpan.Zero });
        session.Start();

        var checkedUpdates = 0;
        var deadline = DateTime.UtcNow + Timeout;
        while (checkedUpdates < 40 && DateTime.UtcNow < deadline)
        {
            if (session.WaitForUpdate(TimeSpan.FromSeconds(1)) is not { } update)
                continue;

            var message = new MatchUpdate(Visibility.ForPlayer(update, 0)!, new Dictionary<string, string> { ["T_MOTE"] = "Mote" });
            var json = NetJson.Serialize(message);
            var back = Assert.IsType<MatchUpdate>(NetJson.Deserialize(json));
            Assert.Equal(System.Text.Encoding.UTF8.GetString(json), System.Text.Encoding.UTF8.GetString(NetJson.Serialize(back)));
            checkedUpdates++;
        }

        session.Dispose();
        Assert.True(checkedUpdates >= 40);
    }
}
