using BrewStone.Client.Ui;
using BrewStone.Engine;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Events;
using BrewStone.Engine.Hosting;
using Godot;

namespace BrewStone.Client.Match;

/// <summary>
/// The match table. Runs a <see cref="GameSession"/> locally, draws the latest
/// <see cref="GameView"/> and turns clicks into commands.
///
/// Playing works by clicks: click a card (or a minion that can attack, or the hero power),
/// then, if asked, a place on the board and a target. Right click or Esc cancels.
/// </summary>
public partial class MatchScreen : Control
{
    private enum Mode
    {
        Idle,
        ChoosingPosition,
        ChoosingTarget,
    }

    private enum ActionKind
    {
        PlayCard,
        HeroPower,
        Attack,
    }

    /// <summary>An action the player has started but not finished (needs a position or a target).</summary>
    private sealed record PendingAction(ActionKind Kind, int SourceId, int? Option, Targeting Targeting)
    {
        public int? Position { get; init; }
        public IReadOnlyList<int> MagneticTargets { get; init; } = Array.Empty<int>();
        public bool Magnetize { get; init; }
    }

    private MatchConfig _config = null!;
    private IMatchConnection _connection = null!;
    private EventLog? _eventLog;
    private int _gameNumber;

    private IReadOnlyList<GameView>? _views;
    /// <summary>Every decision the game waits for (both mulligans are open at once).</summary>
    private IReadOnlyList<Prompt> _prompts = Array.Empty<Prompt>();

    /// <summary>
    /// The decision that matters here: our own when we have one, else the first a human at this
    /// computer has to make (hotseat: one player after the other), else whatever the game waits for.
    /// </summary>
    private Prompt? _prompt =>
        (_config.FixedViewer ? _prompts.FirstOrDefault(p => p.Player == _config.LocalPlayer) : null)
        ?? _prompts.FirstOrDefault(p => _config.IsHuman(p.Player))
        ?? _prompts.FirstOrDefault();
    private int _viewer;
    private int? _handoffShownFor;
    private bool _handoffPending;
    private string? _crash;
    private bool _reconnecting;

    private Mode _mode = Mode.Idle;
    private PendingAction? _pending;

    private readonly List<GameEvent> _newEvents = new();
    private readonly Dictionary<int, Widget> _characterWidgets = new();

    public override void _Ready()
    {
        _config = MatchConfig.Current ?? throw new InvalidOperationException("No match was configured; start from the menu.");

        BuildLayout();
        StartSession(_config);
    }

    public override void _ExitTree()
    {
        _connection?.Dispose();
    }

    /// <summary>Starts a local game (again), or attaches to the network game.</summary>
    private void StartSession(MatchConfig config)
    {
        if (_connection is not null && _connection != config.Network)
            _connection.Dispose();
        _config = config;
        MatchConfig.Current = config;
        ResetTable();
        _connection = config.Connect();
        _gameNumber = config.Network?.MatchNumber ?? 0;
    }

    /// <summary>Clears everything about the previous game.</summary>
    private void ResetTable()
    {
        _views = null;
        _prompts = Array.Empty<Prompt>();
        _crash = null;
        _eventLog = null;
        _handoffShownFor = null;
        _handoffPending = false;
        _newEvents.Clear();
        ResetAnimations();
        CancelAction();
        ClearLog();
    }

    /// <summary>"Ещё раз": a new local game, or asking the opponent for one.</summary>
    private void Rematch()
    {
        if (_config.Network is { } network)
            network.Client.AskRematch();
        else
            StartSession(_config.Rematch());
    }

    public override void _Process(double delta)
    {
        var changed = false;
        if (_config.Network is { } network)
        {
            network.Client.Poll();
            if (network.MatchNumber != _gameNumber)
            {
                // The server started the next game (a rematch).
                _gameNumber = network.MatchNumber;
                ResetTable();
                changed = true;
            }

            while (network.Client.TryGetNotice(out var notice))
            {
                AppendLog($"[color=#9fd8ff]{Texts.Escape(notice)}[/color]");
                ShowBanner(notice, small: true);
            }

            if (!network.Client.IsConnected && !_reconnecting && _connectionLost is null)
            {
                _connectionLost = network.Client.DisconnectReason ?? "Соединение потеряно.";
                changed = true;
            }
        }

        while (_connection.TryGetUpdate(out var update))
            Enqueue(update);
        changed |= PumpQueue();
        UpdateAim(delta);
        UpdateTilt();
        UpdateBoardLean();

        if (changed)
            Render();
    }

    private string? _connectionLost;

    /// <summary>Takes in an update: the new state, the log, prompts and errors.</summary>
    /// <param name="log">False when the animation already wrote the update's log lines.</param>
    private void Handle(SessionUpdate update, bool log = true)
    {
        _views = update.Views.Count == 1 ? new[] { update.Views[0], update.Views[0] } : update.Views;
        if (_eventLog is null)
            StartLog(_views[0]);

        switch (update)
        {
            case EventsUpdate events:
                _prompts = Array.Empty<Prompt>();
                if (!log)
                    break;
                _newEvents.AddRange(events.Events);
                foreach (var over in events.Events.OfType<GameOver>())
                    _exploded.UnionWith(_views[0].Players.Where(p => over.WinnerIndex != p.Index).Select(p => p.Hero.Id));
                foreach (var line in LogLines(events, _views))
                    AppendLog(line);
                break;
            case PromptUpdate prompt:
                _prompts = prompt.All.ToList();
                break;
            case CommandFailed failed when _config.IsHuman(failed.Player):
                ShowToast(Texts.Error(failed.Error));
                if (failed.Error.StartsWith("Engine error", StringComparison.Ordinal))
                    AppendLog($"[color=#ff7b6b]{Texts.Escape(Texts.Error(failed.Error))}[/color]");
                CancelAction();
                break;
            case SessionCrashed crash:
                _crash = crash.Error;
                AppendLog($"[color=#ff7b6b]Движок упал:\n{Texts.Escape(crash.Error)}[/color]");
                break;
        }
    }

    private IEnumerable<string> LogLines(EventsUpdate events, IReadOnlyList<GameView> views)
    {
        if (_eventLog is null)
            StartLog(views[0]);
        foreach (var e in events.Events)
        {
            if (_eventLog!.Describe(e, events, ViewerFor(views[0]), _connection.RevealAll) is { } line)
                yield return line;
        }
    }

    /// <summary>The log starts with who plays whom.</summary>
    private void StartLog(GameView view)
    {
        _eventLog = new EventLog(CardName, view.Players.Select(p => p.Name).ToList());
        var players = view.Players.Select(p => $"{Texts.Escape(p.Name)} ({Texts.ClassName(p.Class)})");
        var seed = _config.Network is null ? $", seed {_config.Seed}" : "";
        AppendLog($"[color=#b5a98f]Партия: {string.Join(" против ", players)}{seed}.[/color]");
    }

    /// <summary>Whose eyes the table is shown through right now.</summary>
    private int ViewerFor(GameView any)
    {
        if (_config.FixedViewer)
            return _config.LocalPlayer;
        if (_prompt is not null)
            return _prompt.Player;
        return any.CurrentPlayer;
    }

    private GameView? View => _views?[_viewer];

    private void Send(Command command)
    {
        CancelAction();
        _connection.Send(command);
    }

    #region Interaction

    private bool CanAct =>
        View is { IsMyTurn: true } && !_queueBusy && _queue.Count == 0 && _prompt is null && _crash is null && _connectionLost is null && !_handoffPending
        && _config.IsHuman(_viewer);

    private void OnHandCardClicked(HandCardView card, MouseButton button)
    {
        if (button == MouseButton.Right)
        {
            CancelAction();
            Render();
            return;
        }

        if (!CanAct || card.Card is null || View!.Me.Hand.All(c => c.Id != card.Id))
            return;

        if (_pending is { Kind: ActionKind.PlayCard } pending && pending.SourceId == card.Id)
        {
            CancelAction();
            Render();
            return;
        }

        if (!card.Playable)
        {
            ShowToast(card.Cost > View.Me.Mana ? "Недостаточно маны." : "Эту карту сейчас нельзя разыграть.");
            return;
        }

        if (card.Options.Count > 0)
        {
            ShowChooseOne(card.Card, card.Options, option => BeginPlay(card, option));
            return;
        }

        BeginPlay(card, null);
    }

    private void BeginPlay(HandCardView card, int? option)
    {
        var targeting = option is { } index ? card.Options[index].Targeting : card.Targeting;
        _pending = new PendingAction(ActionKind.PlayCard, card.Id, option, targeting) { MagneticTargets = card.MagneticTargets };

        if (card.Card!.Type == CardType.Minion && View!.Me.Board.Count > 0)
        {
            _mode = Mode.ChoosingPosition;
            Render();
            return;
        }

        _pending = _pending with { Position = card.Card.Type == CardType.Minion ? 0 : null };
        AfterPosition();
    }

    private void OnSlotClicked(int position)
    {
        if (_mode != Mode.ChoosingPosition || _pending is null)
            return;
        if (View is { } view && position < view.Me.Board.Count
            && _pending.MagneticTargets.Contains(view.Me.Board[position].Id))
        {
            CompleteMagneticPlay(view.Me.Board[position].Id);
            return;
        }
        _pending = _pending with { Position = position };
        AfterPosition();
    }

    private void AfterPosition()
    {
        if (_pending is null)
            return;

        if (_pending.Targeting.TakesTarget && _pending.Targeting.Targets.Count > 0)
        {
            _mode = Mode.ChoosingTarget;
            Render();
            return;
        }

        Complete(null);
    }

    private void CompleteMagneticPlay(int targetId)
    {
        if (_pending is not { } pending || View is not { } view)
            return;

        for (var i = 0; i < view.Me.Board.Count; i++)
        {
            if (view.Me.Board[i].Id != targetId)
                continue;

            _pending = pending with { Position = i, Magnetize = true };
            Complete(null);
            return;
        }

        CancelAction();
        Render();
    }

    private void Complete(int? target)
    {
        if (_pending is not { } pending)
            return;

        Command command = pending.Kind switch
        {
            ActionKind.PlayCard => new PlayCardCommand(pending.SourceId, target, pending.Position, pending.Option)
            {
                Player = _viewer,
                Magnetize = pending.Magnetize,
            },
            ActionKind.HeroPower => new HeroPowerCommand(target, pending.Option) { Player = _viewer },
            _ => new AttackCommand(pending.SourceId, target ?? 0) { Player = _viewer },
        };
        Send(command);
        Render();
    }

    private void OnCharacterClicked(CharacterView character, MouseButton button)
    {
        if (button == MouseButton.Right)
        {
            CancelAction();
            Render();
            return;
        }

        if (_mode == Mode.ChoosingPosition)
        {
            if (_pending is { } pending && pending.MagneticTargets.Contains(character.Id))
                CompleteMagneticPlay(character.Id);
            return;
        }

        if (_mode == Mode.ChoosingTarget && _pending is not null)
        {
            if (_pending.Kind == ActionKind.Attack && _pending.SourceId == character.Id)
            {
                CancelAction();
                Render();
            }
            else if (_pending.Targeting.Targets.Contains(character.Id))
            {
                Complete(character.Id);
            }
            else
            {
                ShowToast("Неподходящая цель.");
            }

            return;
        }

        if (!CanAct || character.Owner != _viewer)
            return;

        if (!character.CanAttack)
        {
            ShowToast(character switch
            {
                { Frozen: true } => "Персонаж заморожен.",
                { Attack: <= 0 } => "У персонажа нет атаки.",
                MinionView { Sleeping: true } => "Существо только что призвано.",
                _ => "Персонаж уже атаковал.",
            });
            return;
        }

        if (character.AttackTargets.Count == 0)
        {
            ShowToast("Некого атаковать.");
            return;
        }

        _pending = new PendingAction(ActionKind.Attack, character.Id, null, new Targeting(true, true, character.AttackTargets));
        _mode = Mode.ChoosingTarget;
        Render();
    }

    private void OnHeroPowerClicked(MouseButton button)
    {
        if (button == MouseButton.Right)
        {
            CancelAction();
            Render();
            return;
        }

        if (!CanAct)
            return;

        var power = View!.Me.HeroPower;
        if (!power.Usable)
        {
            ShowToast(power.UsedThisTurn ? "Сила героя уже использована." : power.Cost > View.Me.Mana ? "Недостаточно маны." : "Нет подходящих целей.");
            return;
        }

        if (power.Options.Count > 0)
        {
            ShowChooseOne(power.Card, power.Options, option => BeginHeroPower(power.Options[option].Targeting, option));
            return;
        }

        BeginHeroPower(power.Targeting, null);
    }

    private void BeginHeroPower(Targeting targeting, int? option)
    {
        _pending = new PendingAction(ActionKind.HeroPower, 0, option, targeting);
        AfterPosition();
    }

    private void OnEndTurn()
    {
        if (!CanAct)
            return;
        Send(new EndTurnCommand { Player = _viewer });
    }

    private void CancelAction()
    {
        _mode = Mode.Idle;
        _pending = null;
        if (_chooseLayer is not null)
            ClearChildren(_chooseLayer);
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (input is InputEventKey { Pressed: true, Keycode: Key.Space } && _animating)
        {
            // Skip what's playing (the rest of the queue plays fast too).
            _skipping = true;
            GetViewport().SetInputAsHandled();
            return;
        }

        if (input is InputEventKey { Pressed: true, Keycode: Key.Escape } && (_pending is not null || _drag is not null))
        {
            EndDrag();
            CancelAction();
            Render();
            GetViewport().SetInputAsHandled();
        }
    }

    #endregion
}
