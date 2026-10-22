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
    }

    private MatchConfig _config = null!;
    private GameSession _session = null!;
    private EventLog _eventLog = null!;

    private IReadOnlyList<GameView>? _views;
    private Prompt? _prompt;
    private int _viewer;
    private int? _handoffShownFor;
    private bool _handoffPending;
    private string? _crash;

    private Mode _mode = Mode.Idle;
    private PendingAction? _pending;

    private readonly List<GameEvent> _newEvents = new();
    private readonly Dictionary<int, Widget> _characterWidgets = new();

    public override void _Ready()
    {
        _config = MatchConfig.Current ?? throw new InvalidOperationException("No match was configured; start from the menu.");
        _eventLog = new EventLog(_config.Cards, new[] { _config.First.Name, _config.Second.Name });

        BuildLayout();
        StartSession(_config);
    }

    public override void _ExitTree()
    {
        _session?.Dispose();
    }

    private void StartSession(MatchConfig config)
    {
        _session?.Dispose();
        _config = config;
        MatchConfig.Current = config;
        _views = null;
        _prompt = null;
        _crash = null;
        _handoffShownFor = null;
        _handoffPending = false;
        CancelAction();
        ClearLog();
        AppendLog($"[color=#b5a98f]Партия: {Texts.Escape(config.First.Name)} ({Texts.ClassName(config.First.Hero.Class)}) против "
                  + $"{Texts.Escape(config.Second.Name)} ({Texts.ClassName(config.Second.Hero.Class)}), seed {config.Seed}.[/color]");

        _session = config.CreateSession();
        _session.Start();
    }

    public override void _Process(double delta)
    {
        var changed = false;
        while (_session.TryGetUpdate(out var update))
        {
            Handle(update);
            changed = true;
        }

        if (changed)
            Render();
    }

    private void Handle(SessionUpdate update)
    {
        _views = update.Views;
        switch (update)
        {
            case EventsUpdate events:
                _prompt = null;
                foreach (var e in events.Events)
                {
                    _newEvents.Add(e);
                    var viewer = _config.HasBot ? 0 : ViewerFor(update.Views[0]);
                    if (_eventLog.Describe(e, events, viewer, _session.RevealAll) is { } line)
                        AppendLog(line);
                }

                break;
            case PromptUpdate prompt:
                _prompt = prompt.Prompt;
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

    /// <summary>Whose eyes the table is shown through right now.</summary>
    private int ViewerFor(GameView any)
    {
        if (_config.HasBot)
            return 0;
        if (_prompt is not null)
            return _prompt.Player;
        return any.CurrentPlayer;
    }

    private GameView? View => _views?[_viewer];

    private void Send(Command command)
    {
        CancelAction();
        _session.Send(command);
    }

    #region Interaction

    private bool CanAct =>
        View is { IsMyTurn: true } && _prompt is null && _crash is null && !_handoffPending && _config.IsHuman(_viewer);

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
        _pending = new PendingAction(ActionKind.PlayCard, card.Id, option, targeting);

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

    private void Complete(int? target)
    {
        if (_pending is not { } pending)
            return;

        Command command = pending.Kind switch
        {
            ActionKind.PlayCard => new PlayCardCommand(pending.SourceId, target, pending.Position, pending.Option) { Player = _viewer },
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
        if (input is InputEventKey { Pressed: true, Keycode: Key.Escape } && _pending is not null)
        {
            CancelAction();
            Render();
            GetViewport().SetInputAsHandled();
        }
    }

    #endregion
}
