using System.Collections.Concurrent;
using System.Reflection;
using BrewStone.Engine.Entities;
using BrewStone.Engine.Events;

namespace BrewStone.Engine.Hosting;

public sealed record SessionOptions
{
    /// <summary>Accept <see cref="DebugCommand"/>s (add cards, fill mana...).</summary>
    public bool AllowCheats { get; init; }

    /// <summary>Show both hands and all secrets in every view (hotseat testing).</summary>
    public bool RevealAll { get; init; }

    /// <summary>Players controlled by a bot, by index.</summary>
    public IReadOnlyDictionary<int, IBot> Bots { get; init; } = new Dictionary<int, IBot>();

    /// <summary>Pause before each bot action, so people can follow what it does.</summary>
    public TimeSpan BotDelay { get; init; } = TimeSpan.FromMilliseconds(700);
}

/// <summary>
/// Runs one game on its own thread. Players (UI, bots, later the network) send
/// <see cref="Command"/>s from any thread and read <see cref="SessionUpdate"/>s back.
/// The engine asks for mulligans and Discover choices synchronously; the session turns
/// those into <see cref="PromptUpdate"/>s and waits for the answer.
///
/// This is the part of the future server that runs a match: the game state only ever
/// changes on the session's thread, and everyone else sees immutable <see cref="GameView"/>s.
/// </summary>
public sealed class GameSession : IDisposable
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> IdProperties = new();

    private readonly BlockingCollection<Command> _commands = new();
    private readonly ConcurrentQueue<SessionUpdate> _updates = new();
    private readonly List<GameEvent> _pending = new();
    private readonly List<BoardStats?> _pendingStats = new();
    private readonly Dictionary<int, CharacterStats> _lastStats = new();
    private readonly Dictionary<int, WeaponStats> _lastWeapons = new();
    private readonly Dictionary<int, HandCardStats> _lastHand = new();
    private readonly Dictionary<int, string> _names = new();

    /// <summary>
    /// For each player: secrets they cast by an effect (Yogg-Saron) that haven't been revealed.
    /// They stay hidden from the other player even when they never reach the secrets zone
    /// (a duplicate, a full zone) or leave it again before the update goes out.
    /// </summary>
    private readonly HashSet<int>[] _effectSecrets = { new(), new() };
    private readonly CancellationTokenSource _stop = new();
    private readonly SessionOptions _options;
    private Thread? _thread;
    private Prompt? _prompt;
    private volatile bool _revealAll;

    public GameSession(GameSetup setup, SessionOptions? options = null)
    {
        _options = options ?? new SessionOptions();
        _revealAll = _options.RevealAll;
        Game = new Game(setup with { Choices = new SessionChoices(this) });
        Game.EventRaised += OnEvent;
    }

    /// <summary>
    /// The game itself. Not thread-safe: only touch it from the session's thread
    /// (or before <see cref="Start"/> / after <see cref="Dispose"/>). Everyone else uses views.
    /// </summary>
    public Game Game { get; }

    public SessionOptions Options => _options;

    /// <summary>
    /// Show both hands and all secrets in the views (see <see cref="SessionOptions.RevealAll"/>).
    /// Can be switched during the game; the next update has the new views.
    /// </summary>
    public bool RevealAll
    {
        get => _revealAll;
        set
        {
            _revealAll = value;
            Send(new RefreshCommand { Player = 0 });
        }
    }

    /// <summary>Raised on the session thread whenever an update is queued.</summary>
    public event Action? UpdateQueued;

    /// <summary>Starts the game on a background thread.</summary>
    public void Start()
    {
        if (_thread is not null)
            throw new InvalidOperationException("The session has already started.");

        // Triggers resolve depth-first (a trigger inside a trigger inside...), so the game gets a
        // roomy stack; Game limits the nesting itself.
        _thread = new Thread(Run, maxStackSize: 16 * 1024 * 1024) { IsBackground = true, Name = "BrewStone game" };
        _thread.Start();
    }

    /// <summary>Queues a command from any thread.</summary>
    public void Send(Command command)
    {
        if (!_commands.IsAddingCompleted)
            _commands.Add(command);
    }

    /// <summary>Takes the next update, if there is one. Call from any thread.</summary>
    public bool TryGetUpdate(out SessionUpdate update) => _updates.TryDequeue(out update!);

    /// <summary>Waits for the next update (for tests and console clients).</summary>
    public SessionUpdate? WaitForUpdate(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (_updates.TryDequeue(out var update))
                return update;
            Thread.Sleep(5);
        }

        return null;
    }

    public void Dispose()
    {
        _stop.Cancel();
        _commands.CompleteAdding();
        if (_thread is not null && _thread != Thread.CurrentThread)
            _thread.Join(TimeSpan.FromSeconds(2));
    }

    private void Run()
    {
        try
        {
            Game.Start();
            PublishEvents();

            while (!_stop.IsCancellationRequested)
            {
                if (Game.Phase == GamePhase.Playing && _options.Bots.TryGetValue(Game.CurrentPlayer.Index, out var bot))
                {
                    if (_stop.Token.WaitHandle.WaitOne(_options.BotDelay))
                        break;
                    Execute(bot.NextAction(Game, Game.CurrentPlayer), fromBot: true);
                    continue;
                }

                Execute(_commands.Take(_stop.Token), fromBot: false);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (InvalidOperationException) when (_commands.IsAddingCompleted)
        {
            // Disposed while waiting for a command.
        }
        catch (Exception exception)
        {
            Queue(new SessionCrashed(exception.ToString()) { Views = BuildViews() });
        }
    }

    private void Execute(Command command, bool fromBot)
    {
        ActionResult result;
        try
        {
            result = Apply(command, fromBot);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A bug in a card. Keep the game going so testing can continue, but say what broke.
            PublishEvents();
            Queue(new CommandFailed(command.Player, $"Engine error: {exception.GetType().Name}: {exception.Message}")
            {
                Views = BuildViews(),
            });
            return;
        }

        if (result.Success)
            PublishEvents();
        else
            Queue(new CommandFailed(command.Player, result.Error ?? "Failed.") { Views = BuildViews() });
    }

    private ActionResult Apply(Command command, bool fromBot)
    {
        if (!fromBot && _options.Bots.ContainsKey(command.Player) && command is not (DebugCommand or RefreshCommand))
            return ActionResult.Fail("That player is controlled by a bot.");

        switch (command)
        {
            case RefreshCommand:
                return ActionResult.Ok();
            case ConcedeCommand:
                return Game.Concede(command.Player);
            case DebugCommand debug:
                return ApplyDebug(debug);
            case MulliganAnswer or ChoiceAnswer:
                return ActionResult.Fail("Nothing to answer right now.");
        }

        if (Game.Phase == GamePhase.Playing && command.Player != Game.CurrentPlayer.Index)
            return ActionResult.Fail("It's not your turn.");

        return command switch
        {
            PlayCardCommand play => Game.PlayCard(play.CardId, play.TargetId, play.Position, play.Option, play.Magnetize),
            AttackCommand attack => Game.Attack(attack.AttackerId, attack.DefenderId),
            HeroPowerCommand power => Game.UseHeroPower(power.TargetId, power.Option),
            EndTurnCommand => Game.EndTurn(),
            _ => ActionResult.Fail($"Unknown command {command.GetType().Name}."),
        };
    }

    private ActionResult ApplyDebug(DebugCommand debug)
    {
        if (!_options.AllowCheats)
            return ActionResult.Fail("Cheats are off in this game.");

        var player = debug.TargetPlayer ?? debug.Player;
        return debug.Action switch
        {
            DebugAction.AddToHand => Game.DebugAddToHand(player, debug.CardId ?? ""),
            DebugAction.Summon => Game.DebugSummon(player, debug.CardId ?? ""),
            DebugAction.FillMana => Game.DebugFillMana(player),
            DebugAction.Draw => Game.DebugDraw(player),
            _ => ActionResult.Fail("Unknown debug action."),
        };
    }

    /// <summary>Called by the engine (on the session thread) when it needs a decision.</summary>
    private T Ask<T>(Prompt prompt, Func<IBot, T> botAnswer, Func<Command, T?> answer)
        where T : class
    {
        PublishEvents();

        if (_options.Bots.TryGetValue(prompt.Player, out var bot))
            return botAnswer(bot);

        _prompt = prompt;
        Queue(new PromptUpdate(prompt) { Views = BuildViews() });

        try
        {
            while (true)
            {
                var command = _commands.Take(_stop.Token);
                if (command.Player == prompt.Player && answer(command) is { } result)
                    return result;
                if (command is RefreshCommand)
                {
                    Queue(new PromptUpdate(prompt) { Views = BuildViews() });
                    continue;
                }

                var error = command is DebugCommand
                    ? "Finish the choice first."
                    : command.Player == prompt.Player
                        ? "Make your choice first."
                        : "Waiting for the other player's choice.";
                Queue(new CommandFailed(command.Player, error) { Views = BuildViews() });
            }
        }
        finally
        {
            _prompt = null;
        }
    }

    /// <summary>
    /// Waits for several mulligans at once: every open prompt is shown to everyone (cards hidden
    /// from the other player), and each answer closes its prompt, until none are left.
    /// </summary>
    private void AskMulligans(Dictionary<int, (MulliganPrompt Prompt, HashSet<int> Ids)> open, IReadOnlyCollection<int>[] answers)
    {
        PublishEvents();
        try
        {
            while (open.Count > 0)
            {
                var prompts = open.OrderBy(o => o.Key).Select(o => (Prompt)o.Value.Prompt).ToList();
                _prompt = prompts[0];
                Queue(new PromptUpdate(prompts[0]) { Others = prompts.Skip(1).ToList(), Views = BuildViews() });

                while (true)
                {
                    var command = _commands.Take(_stop.Token);
                    if (command is MulliganAnswer answer && open.Remove(command.Player, out var asked))
                    {
                        answers[command.Player] = answer.Replace.Where(asked.Ids.Contains).Distinct().ToList();
                        break;
                    }

                    if (command is RefreshCommand)
                        break;

                    var error = command is DebugCommand
                        ? "Finish the choice first."
                        : open.ContainsKey(command.Player)
                            ? "Make your choice first."
                            : "Waiting for the other player's choice.";
                    Queue(new CommandFailed(command.Player, error) { Views = BuildViews() });
                }
            }
        }
        finally
        {
            _prompt = null;
        }
    }

    /// <summary>The prompt the game is waiting on right now (session thread only).</summary>
    internal Prompt? CurrentPrompt => _prompt;

    private void OnEvent(GameEvent gameEvent)
    {
        _pending.Add(gameEvent);
        _pendingStats.Add(TakeStats());

        switch (gameEvent)
        {
            case SpellCastByEffect cast when Game.GetEntity(cast.CardId) is Card { Definition: var spell }
                                             && spell.HasKeyword(Cards.Keyword.Secret):
                _effectSecrets[cast.PlayerIndex].Add(cast.CardId);
                break;
            case SecretRevealed revealed:
                _effectSecrets[revealed.PlayerIndex].Remove(revealed.CardId);
                break;
        }

        var properties = IdProperties.GetOrAdd(gameEvent.GetType(), type => type
            .GetProperties()
            .Where(p => p.Name.EndsWith("Id", StringComparison.Ordinal)
                        && (p.PropertyType == typeof(int) || p.PropertyType == typeof(int?)))
            .ToArray());

        foreach (var property in properties)
        {
            if (property.GetValue(gameEvent) is int id && Name(id) is { } name)
                _names[id] = name;
        }
    }

    private string? Name(int id) => Game.GetEntity(id) switch
    {
        Character character => character.Name,
        Card card => card.Definition.Name,
        Weapon weapon => weapon.Name,
        _ => null,
    };

    private void PublishEvents()
    {
        var events = _pending.ToList();
        var stats = _pendingStats.ToList();
        TakeStats(); // the views below are the new starting point for the next update's changes
        var names = new Dictionary<int, string>(_names);
        _pending.Clear();
        _pendingStats.Clear();
        _names.Clear();
        Queue(new EventsUpdate(events, names) { Views = BuildViews(), HiddenFrom = HiddenCards(), Stats = stats });
    }

    /// <summary>What changed on the table since the last event (null: nothing did).</summary>
    private BoardStats? TakeStats()
    {
        List<CharacterStats>? characters = null;
        foreach (var character in Game.AllCharacters)
        {
            var minion = character as Minion;
            var now = new CharacterStats(
                character.Id,
                character.Attack,
                character.Health,
                character.MaxHealth,
                character is Hero hero ? hero.Armor : 0,
                minion?.HasKeyword(Cards.Keyword.DivineShield) == true,
                character.IsFrozen)
            {
                Keywords = minion?.AllKeywords ?? Cards.Keyword.None,
                Silenced = minion?.IsSilenced == true,
                Immune = character.IsImmune,
                Stealth = character.HasStealth,
                HasDeathrattle = minion?.Deathrattle.Count > 0,
                HasTrigger = minion is not null && (minion.Triggers.Count > 0 || minion.Auras.Count > 0),
            };
            if (_lastStats.TryGetValue(character.Id, out var before) && before == now)
                continue;
            _lastStats[character.Id] = now;
            (characters ??= new List<CharacterStats>()).Add(now);
        }

        List<WeaponStats>? weapons = null;
        foreach (var player in Game.Players)
        {
            if (player.Weapon is not { } weapon)
                continue;
            var now = new WeaponStats(player.Index, weapon.Id, weapon.Attack, weapon.Durability);
            if (_lastWeapons.TryGetValue(player.Index, out var before) && before == now)
                continue;
            _lastWeapons[player.Index] = now;
            (weapons ??= new List<WeaponStats>()).Add(now);
        }

        List<HandCardStats>? hand = null;
        foreach (var card in Game.Players.SelectMany(p => p.Hand))
        {
            var definition = card.Definition;
            var now = new HandCardStats(card.Id, Game.GetCost(card), definition.Attack + card.BuffAttack,
                (definition.Type == Cards.CardType.Weapon ? definition.Durability : definition.Health) + card.BuffHealth);
            if (_lastHand.TryGetValue(card.Id, out var before) && before == now)
                continue;
            _lastHand[card.Id] = now;
            (hand ??= new List<HandCardStats>()).Add(now);
        }

        return characters is null && weapons is null && hand is null
            ? null
            : new BoardStats(characters ?? (IReadOnlyList<CharacterStats>)Array.Empty<CharacterStats>())
            {
                Weapons = weapons ?? (IReadOnlyList<WeaponStats>)Array.Empty<WeaponStats>(),
                Hand = hand ?? (IReadOnlyList<HandCardStats>)Array.Empty<HandCardStats>(),
            };
    }

    /// <summary>For each player: the ids of the cards in the other player's hand, deck and secrets.</summary>
    private IReadOnlyList<IReadOnlySet<int>> HiddenCards() =>
        Game.Players
            .Select(p => (IReadOnlySet<int>)p.Opponent.Hand.Concat(p.Opponent.Deck).Concat(p.Opponent.Secrets)
                .Select(c => c.Id)
                .Concat(_effectSecrets[p.Opponent.Index])
                .ToHashSet())
            .ToList();

    private IReadOnlyList<GameView> BuildViews() =>
        Game.Players.Select(p => GameView.Build(Game, p.Index, _revealAll)).ToList();

    private void Queue(SessionUpdate update)
    {
        _updates.Enqueue(update);
        UpdateQueued?.Invoke();
    }

    private sealed class SessionChoices : IPlayerChoices
    {
        private readonly GameSession _session;

        public SessionChoices(GameSession session) => _session = session;

        public IReadOnlyList<IReadOnlyCollection<int>> MulliganAll(Game game, IReadOnlyList<Player> players)
        {
            var answers = new IReadOnlyCollection<int>[players.Count];
            var open = new Dictionary<int, (MulliganPrompt, HashSet<int>)>();
            foreach (var player in players)
            {
                var hand = player.Hand.ToList();
                if (_session._options.Bots.TryGetValue(player.Index, out var bot))
                    answers[player.Index] = bot.Mulligan(game, player, hand);
                else
                    open[player.Index] = (Prompt(player, hand), hand.Select(c => c.Id).ToHashSet());
            }

            _session.AskMulligans(open, answers);
            return answers;
        }

        private static MulliganPrompt Prompt(Player player, IReadOnlyList<Card> hand) =>
            new(hand.Select(c => CardInfo.From(c.Definition)).ToList(), hand.Select(c => c.Id).ToList())
            {
                Player = player.Index,
            };

        public IReadOnlyCollection<int> Mulligan(Game game, Player player, IReadOnlyList<Card> startingHand)
        {
            var prompt = Prompt(player, startingHand);

            var ids = startingHand.Select(c => c.Id).ToHashSet();
            return _session.Ask<IReadOnlyCollection<int>>(
                prompt,
                bot => bot.Mulligan(game, player, startingHand),
                command => command is MulliganAnswer answer
                    ? answer.Replace.Where(ids.Contains).Distinct().ToList()
                    : null);
        }

        public int Choose(Game game, Player player, ChoiceRequest request)
        {
            var source = request.Source switch
            {
                Card card => card.Definition.Name,
                Character character => character.Name,
                _ => "",
            };
            var prompt = new ChoicePrompt(request.Kind, request.Options.Select(CardInfo.From).ToList(), source)
            {
                Player = player.Index,
            };

            var answer = _session.Ask<object>(
                prompt,
                bot => bot.Choose(game, player, request),
                command => command is ChoiceAnswer choice && choice.Index >= 0 && choice.Index < request.Options.Count
                    ? (object)choice.Index
                    : null);
            return (int)answer;
        }
    }
}
