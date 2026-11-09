using BrewStone.Engine.Cards;
using BrewStone.Engine.Decks;
using BrewStone.Engine.Events;
using BrewStone.Engine.Hosting;

namespace BrewStone.Engine.Tests;

/// <summary>The threaded game session the client (and later the server) runs games with.</summary>
public class SessionTests
{
    [Fact]
    public void Concurrent_sessions_keep_their_snapshot_stats_and_effects()
    {
        GameSession Create(string id)
        {
            var format = GameFormat.Get(id);
            var cards = FormatTestCards.Load(format);
            return new GameSession(new GameSetup
            {
                First = new PlayerSetup { Name = "A", Hero = cards.Get("T_HERO_MAGE"), Deck = Array.Empty<CardDefinition>() },
                Second = new PlayerSetup { Name = "B", Hero = cards.Get("T_HERO_WARLOCK"), Deck = Array.Empty<CardDefinition>() },
                Cards = cards, Format = format, CoinId = TestCards.CoinId,
            }, new SessionOptions { AllowCheats = true });
        }

        using var early = Create("standard-2017-12");
        StartGame(early);
        using var late = Create("standard-2018-03");
        StartGame(late);

        foreach (var session in new[] { early, late })
        {
            session.Send(new DebugCommand(DebugAction.FillMana) { Player = 0 });
            Next<EventsUpdate>(session);
            session.Send(new DebugCommand(DebugAction.AddToHand, "CFM_020") { Player = 0 });
            var raza = Next<EventsUpdate>(session).Views[0].Me.Hand.Last();
            session.Send(new PlayCardCommand(raza.Id) { Player = 0 });
            Assert.Equal(session == early ? 0 : 1, Next<EventsUpdate>(session).Views[0].Me.HeroPower.Cost);
        }

        // Return to the first session after the second has resolved its nerfed effect.
        foreach (var session in new[] { late, early })
        {
            session.Send(new DebugCommand(DebugAction.AddToHand, "LOOT_149") { Player = 0 });
            var view = Next<EventsUpdate>(session).Views[0];
            Assert.Equal(session == early ? 5 : 2, view.Me.Hand.Last().Card!.Attack);
            Assert.Equal(session == early ? 0 : 1, view.Me.HeroPower.Cost);
        }
    }

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private const string ExtraCards = """
        { "id": "T_SEEKER", "name": "Seeker", "type": "minion", "cost": 1, "attack": 1, "health": 1,
          "battlecry": [ { "do": "discover", "where": { "type": "spell" } } ] },
        { "id": "T_SPLIT_SPELL", "name": "Split Spell", "type": "spell", "cost": 1, "chooseOne": ["T_SPLIT_A", "T_SPLIT_B"] },
        { "id": "T_SPLIT_A", "name": "Big Hit", "type": "spell", "cost": 1, "collectible": false, "target": "anyMinion",
          "effects": [ { "do": "damage", "amount": 3, "to": "target" } ] },
        { "id": "T_SPLIT_B", "name": "Draw", "type": "spell", "cost": 1, "collectible": false,
          "effects": [ { "do": "draw" } ] }
        """;

    private static GameSession NewSession(SessionOptions? options = null, CardDatabase? cards = null) => new(
        new GameSetup
        {
            First = TestDecks.Mage("Alice"),
            Second = TestDecks.Warlock("Bob"),
            Seed = 5,
            Cards = cards ?? TestCards.Database,
            CoinId = TestCards.CoinId,
        },
        options);

    private static T Next<T>(GameSession session) where T : SessionUpdate
    {
        while (true)
        {
            var update = session.WaitForUpdate(Timeout) ?? throw new TimeoutException($"No {typeof(T).Name}.");
            if (update is SessionCrashed crash)
                throw new InvalidOperationException(crash.Error);
            if (update is T wanted)
                return wanted;
        }
    }

    private static GameView StartGame(GameSession session)
    {
        session.Start();
        var first = Next<PromptUpdate>(session);
        session.Send(new MulliganAnswer(Array.Empty<int>()) { Player = first.Prompt.Player });
        var second = Next<PromptUpdate>(session);
        session.Send(new MulliganAnswer(Array.Empty<int>()) { Player = second.Prompt.Player });
        return Next<EventsUpdate>(session).Views[0];
    }

    [Fact]
    public void Both_players_mulligan_at_the_same_time()
    {
        using var session = NewSession();
        session.Start();

        var update = Next<PromptUpdate>(session);
        var prompts = update.All.Cast<MulliganPrompt>().ToList();
        Assert.Equal(new[] { 0, 1 }, prompts.Select(p => p.Player));
        Assert.Equal(3, prompts[0].CardIds.Count);
        Assert.Equal(4, prompts[1].CardIds.Count);

        // Each player sees only their own cards.
        var forBob = (PromptUpdate)Visibility.ForPlayer(update, 1)!;
        Assert.Empty(((MulliganPrompt)forBob.Prompt).CardIds);
        Assert.Equal(4, ((MulliganPrompt)forBob.Others[0]).CardIds.Count);

        // The second player answers first; then only the first player's prompt is left.
        session.Send(new MulliganAnswer(new[] { prompts[1].CardIds[0] }) { Player = 1 });
        var left = Next<PromptUpdate>(session);
        Assert.Equal(0, left.Prompt.Player);
        Assert.Empty(left.Others);

        session.Send(new MulliganAnswer(Array.Empty<int>()) { Player = 1 });
        Assert.Contains("other player", Next<CommandFailed>(session).Error);

        session.Send(new MulliganAnswer(Array.Empty<int>()) { Player = 0 });
        var started = Next<EventsUpdate>(session);
        Assert.Contains(started.Events, e => e is MulliganDone { PlayerIndex: 1, ReplacedCardIds.Count: 1 });
        Assert.Contains(started.Events, e => e is TurnStarted { PlayerIndex: 0, Turn: 1 });
        Assert.True(started.Views[0].IsMyTurn);
    }

    [Fact]
    public void Views_hide_the_opponents_hand_and_secrets()
    {
        using var session = NewSession();
        var view = StartGame(session);

        Assert.All(view.Me.Hand, card => Assert.NotNull(card.Card));
        Assert.All(view.Opponent.Hand, card => Assert.Null(card.Card));
        Assert.Equal(5, view.Opponent.Hand.Count); // 4 cards and The Coin
    }

    [Fact]
    public void Revealing_shows_both_hands()
    {
        using var session = NewSession(new SessionOptions { RevealAll = true });
        var view = StartGame(session);

        Assert.All(view.Opponent.Hand, card => Assert.NotNull(card.Card));
    }

    [Fact]
    public void Commands_from_the_wrong_player_are_refused()
    {
        using var session = NewSession();
        StartGame(session);

        session.Send(new EndTurnCommand { Player = 1 });
        Assert.Contains("not your turn", Next<CommandFailed>(session).Error);

        session.Send(new EndTurnCommand { Player = 0 });
        var update = Next<EventsUpdate>(session);
        Assert.Contains(update.Events, e => e is TurnStarted { PlayerIndex: 1 });
        Assert.True(update.Views[1].IsMyTurn);
    }

    [Fact]
    public void Playable_cards_and_their_targets_are_in_the_view()
    {
        var cards = TestCards.With(ExtraCards);
        using var session = NewSession(new SessionOptions { AllowCheats = true }, cards);
        StartGame(session);

        session.Send(new DebugCommand(DebugAction.FillMana) { Player = 0 });
        Next<EventsUpdate>(session);
        session.Send(new DebugCommand(DebugAction.Summon, "T_FOOTMAN", TargetPlayer: 1) { Player = 0 });
        Next<EventsUpdate>(session);
        session.Send(new DebugCommand(DebugAction.AddToHand, "T_SPLIT_SPELL") { Player = 0 });
        var view = Next<EventsUpdate>(session).Views[0];

        var split = view.Me.Hand.Single(c => c.Card?.Id == "T_SPLIT_SPELL");
        Assert.True(split.Playable);
        Assert.Equal(2, split.Options.Count);
        Assert.True(split.Options[0].Targeting.TakesTarget);
        Assert.Equal(new[] { view.Opponent.Board[0].Id }, split.Options[0].Targeting.Targets);
        Assert.False(split.Options[1].Targeting.TakesTarget);

        var footman = view.Opponent.Board[0];
        session.Send(new PlayCardCommand(split.Id, footman.Id, Option: 0) { Player = 0 });
        var after = Next<EventsUpdate>(session);
        Assert.Contains(after.Events, e => e is DamageDealt { Amount: 3 } d && d.TargetId == footman.Id);
        Assert.Equal("Footman", after.Names[footman.Id]);
        Assert.True(after.Views[0].CheatsUsed);
    }

    [Fact]
    public void Cheats_are_refused_unless_allowed()
    {
        using var session = NewSession();
        StartGame(session);

        session.Send(new DebugCommand(DebugAction.FillMana) { Player = 0 });
        Assert.Contains("Cheats are off", Next<CommandFailed>(session).Error);
    }

    [Fact]
    public void Discover_waits_for_the_players_pick()
    {
        var cards = TestCards.With(ExtraCards);
        using var session = NewSession(new SessionOptions { AllowCheats = true }, cards);
        StartGame(session);

        session.Send(new DebugCommand(DebugAction.AddToHand, "T_SEEKER") { Player = 0 });
        var seeker = Next<EventsUpdate>(session).Views[0].Me.Hand.Single(c => c.Card?.Id == "T_SEEKER");
        var handBefore = PlayAndWait(session, seeker.Id).Views[0].Me.Hand.Count;

        session.Send(new ChoiceAnswer(1) { Player = 0 });
        var after = Next<EventsUpdate>(session);
        Assert.Contains(after.Events, e => e is ChoiceMade { Chosen: 1 });
        Assert.Equal(handBefore + 1, after.Views[0].Me.Hand.Count);
    }

    private static PromptUpdate PlayAndWait(GameSession session, int cardId)
    {
        session.Send(new PlayCardCommand(cardId) { Player = 0 });
        var update = Next<PromptUpdate>(session);
        var prompt = Assert.IsType<ChoicePrompt>(update.Prompt);
        Assert.Equal(ChoiceKind.Discover, prompt.Kind);
        Assert.Equal("Seeker", prompt.SourceName);
        Assert.Equal(3, prompt.Options.Count);

        // Other commands wait until the choice is made.
        session.Send(new EndTurnCommand { Player = 0 });
        Assert.Contains("choice first", Next<CommandFailed>(session).Error);
        return update;
    }

    [Fact]
    public void Concede_ends_the_game_on_any_turn()
    {
        using var session = NewSession();
        StartGame(session);

        session.Send(new ConcedeCommand { Player = 1 });
        var update = Next<EventsUpdate>(session);
        Assert.Contains(update.Events, e => e is GameOver { WinnerIndex: 0 });
        Assert.Equal(GamePhase.Over, update.Views[0].Phase);
        Assert.Equal(0, update.Views[1].Winner);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Two_bots_finish_a_game(int seed)
    {
        using var session = new GameSession(
            new GameSetup
            {
                First = TestDecks.Warrior("Bot 1"),
                Second = TestDecks.Warlock("Bot 2"),
                Seed = (ulong)seed,
                Cards = TestCards.Database,
                CoinId = TestCards.CoinId,
            },
            new SessionOptions
            {
                Bots = new Dictionary<int, IBot> { [0] = new SimpleBot(seed), [1] = new SimpleBot(seed + 100) },
                BotDelay = TimeSpan.Zero,
            });
        session.Start();

        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            var update = session.WaitForUpdate(Timeout) ?? throw new TimeoutException("The bots got stuck.");
            if (update is SessionCrashed crash)
                throw new InvalidOperationException(crash.Error);
            Assert.False(update is CommandFailed { Error: var error } && error.StartsWith("Engine error"), (update as CommandFailed)?.Error);
            if (update.Views[0].Phase == GamePhase.Over)
                return;
        }

        throw new TimeoutException("The game didn't end.");
    }

    [Fact]
    public void Human_commands_for_a_bot_player_are_refused()
    {
        using var session = NewSession(new SessionOptions
        {
            Bots = new Dictionary<int, IBot> { [1] = new SimpleBot() },
            BotDelay = TimeSpan.Zero,
        });
        session.Start();

        var mulligan = Next<PromptUpdate>(session);
        Assert.Equal(0, mulligan.Prompt.Player);
        session.Send(new MulliganAnswer(Array.Empty<int>()) { Player = 0 });
        Next<EventsUpdate>(session);

        session.Send(new ConcedeCommand { Player = 1 });
        Assert.Contains("bot", Next<CommandFailed>(session).Error);
    }
}

/// <summary>Random decks for quick tests, and picking a class's basic hero.</summary>
public class RandomDeckTests
{
    [Fact]
    public void The_collectible_hero_wins_over_a_token_hero_of_the_same_class()
    {
        var cards = TestCards.With("""
            { "id": "A_TOKEN_HERO", "name": "Demon Lord", "type": "hero", "class": "warlock", "health": 15, "heroPower": "T_HP_PACT", "collectible": false },
            { "id": "T_REAL_HERO", "name": "Real Warlock", "type": "hero", "class": "warlock", "health": 30, "heroPower": "T_HP_PACT", "collectible": true }
            """);

        Assert.Equal("T_REAL_HERO", RandomDeck.HeroFor(cards, CardClass.Warlock)!.Id);
    }

    [Fact]
    public void Random_decks_are_legal()
    {
        var deck = RandomDeck.Build(TestCards.Database, CardClass.Mage, "P1", format: null, seed: 7);

        Assert.Equal(DeckRules.DeckSize, deck.Deck.Count);
        Assert.Empty(DeckRules.Validate(deck.Hero, deck.Deck));
    }
}

/// <summary>What each player is allowed to learn from an update (what a server sends them).</summary>
public class VisibilityTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static T Next<T>(GameSession session) where T : SessionUpdate
    {
        while (true)
        {
            var update = session.WaitForUpdate(Timeout) ?? throw new TimeoutException(typeof(T).Name);
            if (update is T wanted)
                return wanted;
        }
    }

    private static GameSession Started()
    {
        var cards = TestCards.With("""
            { "id": "T_NEGATE", "name": "Negate", "type": "spell", "cost": 3, "keywords": ["secret"],
              "triggers": [ { "on": "spellCast", "scope": "enemy", "effects": [ { "do": "counter" } ] } ] },
            { "id": "T_TWO_NEGATES", "name": "Two Negates", "type": "spell", "cost": 0,
              "effects": [ { "do": "castRandomSpell", "where": { "id": "T_NEGATE" }, "count": 2 } ] }
            """);
        var session = new GameSession(new GameSetup
        {
            First = TestDecks.Mage("Alice"),
            Second = TestDecks.Warlock("Bob"),
            Cards = cards,
            CoinId = TestCards.CoinId,
        }, new SessionOptions { AllowCheats = true });
        session.Start();
        for (var player = 0; player < 2; player++)
        {
            Next<PromptUpdate>(session);
            session.Send(new MulliganAnswer(Array.Empty<int>()) { Player = player });
        }

        Next<EventsUpdate>(session);
        return session;
    }

    [Fact]
    public void Only_the_owner_learns_what_was_drawn()
    {
        using var session = Started();
        session.Send(new EndTurnCommand { Player = 0 });
        var update = Next<EventsUpdate>(session);
        var draw = update.Events.OfType<CardDrawn>().Single();
        Assert.Equal(1, draw.PlayerIndex);

        var bobs = (EventsUpdate)Visibility.ForPlayer(update, 1)!;
        var alices = (EventsUpdate)Visibility.ForPlayer(update, 0)!;
        Assert.NotEqual("", bobs.Events.OfType<CardDrawn>().Single().CardDefinitionId);
        Assert.Equal("", alices.Events.OfType<CardDrawn>().Single().CardDefinitionId);
        Assert.False(alices.Names.ContainsKey(draw.CardId));
        Assert.Equal(0, alices.Views.Single().Viewer);
    }

    [Fact]
    public void A_secret_stays_secret_from_the_opponent()
    {
        using var session = Started();
        session.Send(new DebugCommand(DebugAction.FillMana) { Player = 0 });
        Next<EventsUpdate>(session);
        session.Send(new DebugCommand(DebugAction.AddToHand, "T_NEGATE") { Player = 0 });
        var secret = Next<EventsUpdate>(session).Views[0].Me.Hand.Single(c => c.Card?.Id == "T_NEGATE");
        session.Send(new PlayCardCommand(secret.Id) { Player = 0 });
        var update = Next<EventsUpdate>(session);

        var bobs = (EventsUpdate)Visibility.ForPlayer(update, 1)!;
        Assert.Equal("", bobs.Events.OfType<CardPlayed>().Single().CardDefinitionId);
        Assert.False(bobs.Names.ContainsKey(secret.Id));
        Assert.Null(bobs.Views.Single().Opponent.Secrets.Single().Card);
        Assert.Equal("T_NEGATE", ((EventsUpdate)Visibility.ForPlayer(update, 0)!).Events.OfType<CardPlayed>().Single().CardDefinitionId);
    }

    [Fact]
    public void Updates_carry_the_stats_as_they_change()
    {
        using var session = Started();
        session.Send(new DebugCommand(DebugAction.Summon, TestCards.Brute.Id, TargetPlayer: 1) { Player = 0 });
        var summoned = Next<EventsUpdate>(session);
        var brute = summoned.Views[0].Opponent.Board.Single();
        Assert.Equal(summoned.Events.Count, summoned.Stats.Count);

        session.Send(new DebugCommand(DebugAction.AddToHand, TestCards.Blaze.Id) { Player = 0 });
        var added = Next<EventsUpdate>(session).Views[0].Me.Hand.Last();
        session.Send(new DebugCommand(DebugAction.FillMana) { Player = 0 });
        Next<EventsUpdate>(session);
        session.Send(new PlayCardCommand(added.Id, brute.Id, null, null) { Player = 0 });
        var played = Next<EventsUpdate>(session);

        // At the damage event the 4/5 is at -1 health, before it dies.
        var hit = played.Events.ToList().FindIndex(e => e is DamageDealt d && d.TargetId == brute.Id);
        var atHit = played.Stats[hit]!.Characters.Single(c => c.Id == brute.Id);
        Assert.Equal(-1, atHit.Health);
    }

    [Fact]
    public void Costs_of_the_other_players_hand_arent_sent()
    {
        using var session = Started();
        session.Send(new RefreshCommand { Player = 0 });
        var views = Next<EventsUpdate>(session).Views;
        var stats = new BoardStats(Array.Empty<CharacterStats>())
        {
            Hand = new[] { new HandCardStats(5, 1, 0, 0), new HandCardStats(77, 2, 0, 0) },
        };
        var update = new EventsUpdate(new GameEvent[] { new TurnEnded(0) }, new Dictionary<int, string>())
        {
            Views = views,
            HiddenFrom = new IReadOnlySet<int>[] { new HashSet<int> { 77 }, new HashSet<int> { 5 } },
            Stats = new[] { stats },
        };

        var forAlice = (EventsUpdate)Visibility.ForPlayer(update, 0)!;
        Assert.Equal(5, Assert.Single(forAlice.Stats[0]!.Hand).Id);
        var forBob = (EventsUpdate)Visibility.ForPlayer(update, 1)!;
        Assert.Equal(77, Assert.Single(forBob.Stats[0]!.Hand).Id);
    }

    [Fact]
    public void Secrets_cast_by_an_effect_stay_hidden_even_when_they_dont_stick()
    {
        using var session = Started();
        session.Send(new DebugCommand(DebugAction.AddToHand, "T_TWO_NEGATES") { Player = 0 });
        var views = Next<EventsUpdate>(session).Views;
        var card = views[0].Me.Hand.Last(c => c.Card!.Id == "T_TWO_NEGATES");
        session.Send(new PlayCardCommand(card.Id) { Player = 0 });

        var update = Next<EventsUpdate>(session);
        var casts = update.Events.OfType<SpellCastByEffect>().ToList();
        Assert.Equal(2, casts.Count); // the second is a duplicate and doesn't become a secret
        var bobs = (EventsUpdate)Visibility.ForPlayer(update, 1)!;
        Assert.All(bobs.Events.OfType<SpellCastByEffect>(), c => Assert.Equal("", c.CardDefinitionId));
        Assert.DoesNotContain(bobs.Names.Values, n => n == "Negate");
        var alices = (EventsUpdate)Visibility.ForPlayer(update, 0)!;
        Assert.All(alices.Events.OfType<SpellCastByEffect>(), c => Assert.Equal("T_NEGATE", c.CardDefinitionId));
    }

    [Fact]
    public void A_secret_cast_by_an_effect_stays_hidden_from_the_other_player()
    {
        using var session = Started();
        session.Send(new RefreshCommand { Player = 0 });
        var views = Next<EventsUpdate>(session).Views;
        var update = new EventsUpdate(new GameEvent[] { new SpellCastByEffect(0, 77, "T_ICE_WALL", null) }, new Dictionary<int, string>())
        {
            Views = views,
            HiddenFrom = new IReadOnlySet<int>[] { new HashSet<int>(), new HashSet<int> { 77 } },
        };

        var forOwner = (EventsUpdate)Visibility.ForPlayer(update, 0)!;
        var forOther = (EventsUpdate)Visibility.ForPlayer(update, 1)!;
        Assert.Equal("T_ICE_WALL", ((SpellCastByEffect)forOwner.Events[0]).CardDefinitionId);
        Assert.Equal("", ((SpellCastByEffect)forOther.Events[0]).CardDefinitionId);
    }

    [Fact]
    public void Refusals_and_prompt_contents_only_go_to_their_player()
    {
        using var session = Started();
        session.Send(new EndTurnCommand { Player = 1 });
        var failed = Next<CommandFailed>(session);

        Assert.Null(Visibility.ForPlayer(failed, 0));
        Assert.NotNull(Visibility.ForPlayer(failed, 1));

        var prompt = new PromptUpdate(new ChoicePrompt(ChoiceKind.Discover, new[] { CardInfo.From(TestCards.Mote) }, "Seeker") { Player = 0 })
        {
            Views = failed.Views,
        };
        Assert.Empty(((ChoicePrompt)((PromptUpdate)Visibility.ForPlayer(prompt, 1)!).Prompt).Options);
        Assert.Single(((ChoicePrompt)((PromptUpdate)Visibility.ForPlayer(prompt, 0)!).Prompt).Options);
    }
}
