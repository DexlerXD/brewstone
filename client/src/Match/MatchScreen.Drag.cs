using BrewStone.Client.Ui;
using BrewStone.Engine;
using BrewStone.Engine.Cards;
using BrewStone.Engine.Hosting;
using Godot;

namespace BrewStone.Client.Match;

/// <summary>
/// Playing cards by dragging them, like in Hearthstone: a minion is dragged into a gap on the
/// board, a spell without a target anywhere over the table; a spell with a target is held up
/// and the arrow follows the mouse to its target. A press and release without moving is still
/// a click, so the click way works too.
/// </summary>
public partial class MatchScreen
{
    private const float DragThreshold = 12;

    /// <summary>A card pressed in hand; it becomes a drag once the mouse moves far enough.</summary>
    private sealed class DragState
    {
        public required HandCardView Card { get; init; }
        public required Vector2 Start { get; init; }
        public bool Dragging { get; set; }

        /// <summary>The card under the mouse (minions and untargeted spells); null while aiming.</summary>
        public Control? Ghost { get; set; }
    }

    private DragState? _drag;

    /// <summary>Where a dragged minion would go on our board (the gap), if it's over the board.</summary>
    private int? _dragSlot;
    private int? _dragMagneticTarget;
    private MagneticBeam _magneticBeam = null!;

    private string UnplayableCardMessage(HandCardView card) =>
        card.Cost > View!.Me.Mana ? "Недостаточно маны."
        : View.Me.Board.Count >= global::BrewStone.Engine.Player.MaxBoardSize
            && card.Keywords.HasFlag(Keyword.Magnetic)
            ? "Полный стол: в этом историческом формате для магнетизма нужно свободное место."
        : "Эту карту сейчас нельзя разыграть.";

    private void UpdateMagneticAttraction()
    {
        if (!CanAct || _drag is not { Dragging: true, Ghost: { } ghost } drag || !IsInstanceValid(ghost)
            || View?.Me.Hand.FirstOrDefault(c => c.Id == drag.Card.Id) is not { Playable: true } card)
        {
            _magneticBeam.Clear();
            return;
        }

        var mouse = GetGlobalMousePosition();
        var candidates = card.MagneticTargets
            .Where(id => _characterWidgets.TryGetValue(id, out var widget) && IsInstanceValid(widget))
            .Select(id => (Id: id, Rect: _characterWidgets[id].GetGlobalRect()))
            .Select(p => (p.Id, p.Rect, Distance: mouse.DistanceTo(new Vector2(
                Mathf.Clamp(mouse.X, p.Rect.Position.X, p.Rect.End.X),
                Mathf.Clamp(mouse.Y, p.Rect.Position.Y, p.Rect.End.Y)))))
            .Where(p => p.Distance < 160)
            .OrderBy(p => p.Id == _dragMagneticTarget ? 0 : 1).ThenBy(p => p.Distance).ToList();
        if (candidates.Count == 0) { _magneticBeam.Clear(); return; }
        var target = candidates[0];
        var destination = target.Rect.GetCenter();
        var origin = ghost.GetGlobalRect().GetCenter();
        origin += (destination - origin).Normalized() * Mathf.Min(ghost.Size.X * 0.3f, origin.DistanceTo(destination) * 0.3f);
        _magneticBeam.ShowAttraction(origin, destination, 1 - target.Distance / 160f, target.Id == _dragMagneticTarget);
    }

    private void OnHandCardPressed(HandCardView card)
    {
        if (_drag is not null)
            return;
        _drag = new DragState { Card = card, Start = GetGlobalMousePosition() };
    }

    public override void _Input(InputEvent input)
    {
        if (_drag is not { } drag)
            return;

        switch (input)
        {
            case InputEventMouseMotion:
                if (!drag.Dragging && GetGlobalMousePosition().DistanceTo(drag.Start) > DragThreshold)
                    StartDrag(drag);
                if (drag.Dragging)
                    MoveDrag(drag);
                break;

            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false }:
                _drag = null;
                if (drag.Dragging)
                    Drop(drag);
                else
                    OnHandCardClicked(drag.Card, MouseButton.Left); // a click
                GetViewport().SetInputAsHandled();
                break;

            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } when drag.Dragging:
                _drag = null;
                EndDrag();
                CancelAction();
                Render();
                GetViewport().SetInputAsHandled();
                break;
        }
    }

    private void StartDrag(DragState drag)
    {
        var card = drag.Card;
        if (!CanAct || card.Card is null || View!.Me.Hand.All(c => c.Id != card.Id))
        {
            _drag = null;
            return;
        }

        if (!card.Playable)
        {
            _drag = null;
            ShowToast(UnplayableCardMessage(card));
            return;
        }

        drag.Dragging = true;
        CancelAction();
        ClearChildren(_previewLayer);

        // A spell with a target: held up over the table, and the arrow follows the mouse.
        if (card.Options.Count == 0 && card.Card.Type != CardType.Minion
            && card.Targeting.TakesTarget && card.Targeting.Targets.Count > 0)
        {
            _pending = new PendingAction(ActionKind.PlayCard, card.Id, null, card.Targeting);
            _mode = Mode.ChoosingTarget;
            Render();
            return;
        }

        // Anything else follows the mouse.
        var ghost = CardFace.Create(card.Card, 0.9f, card.Cost, card.Attack, card.Health, View.Me);
        ghost.ZIndex = 50;
        _floats.AddChild(ghost);
        drag.Ghost = ghost;
        MoveDrag(drag);
        Render();
    }

    private void MoveDrag(DragState drag)
    {
        var mouse = GetGlobalMousePosition();
        if (drag.Ghost is not { } ghost || !IsInstanceValid(ghost))
            return;

        ghost.Position = mouse - ghost.Size / 2;

        var magneticTarget = drag.Card.MagneticTargets.FirstOrDefault(id =>
            _characterWidgets.TryGetValue(id, out var widget) && IsInstanceValid(widget) && widget.GetGlobalRect().HasPoint(mouse));
        // Hearthstone's insertion gesture: dropping immediately to the left fuses with that mech.
        if (magneticTarget == 0)
            magneticTarget = drag.Card.MagneticTargets
                .Where(id => _characterWidgets.TryGetValue(id, out var candidate) && IsInstanceValid(candidate))
                .Select(id => (Id: id, Rect: _characterWidgets[id].GetGlobalRect()))
                .Where(p => mouse.X >= p.Rect.Position.X - p.Rect.Size.X * 0.65f && mouse.X < p.Rect.Position.X
                    && mouse.Y >= p.Rect.Position.Y - 16 && mouse.Y <= p.Rect.End.Y + 16)
                .OrderBy(p => p.Rect.Position.X - mouse.X)
                .Select(p => p.Id).FirstOrDefault();
        int? slot = null;
        if (magneticTarget == 0 && drag.Card.Card!.Type == CardType.Minion && OverOurBoard(mouse)
            && View is { } view && view.Me.Board.Count < global::BrewStone.Engine.Player.MaxBoardSize)
            slot = SlotAt(view.Me.Board.Count, mouse.X);
        int? host = magneticTarget == 0 ? null : magneticTarget;
        if (slot != _dragSlot || host != _dragMagneticTarget)
        {
            _dragSlot = slot;
            _dragMagneticTarget = host;
            Render();
        }
    }

    private void Drop(DragState drag)
    {
        var mouse = GetGlobalMousePosition();
        var card = drag.Card;
        var slot = _dragSlot;
        var magneticTarget = _dragMagneticTarget;
        EndDrag();

        // Aiming a spell: dropped on a target plays it, anywhere else puts it back.
        if (_mode == Mode.ChoosingTarget && _pending is { Kind: ActionKind.PlayCard } aiming)
        {
            var target = _characterWidgets.FirstOrDefault(w => IsInstanceValid(w.Value) && w.Value.GetGlobalRect().HasPoint(mouse)).Key;
            if (target != 0 && aiming.Targeting.Targets.Contains(target))
            {
                Complete(target);
                return;
            }

            CancelAction();
            Render();
            return;
        }

        // Back into the hand: nothing happens.
        if (mouse.Y > 1080 - CardFace.BaseSize.Y * HandScale - 20 || View is not { } view)
        {
            Render();
            return;
        }

        if (magneticTarget is { } host)
        {
            _pending = new PendingAction(ActionKind.PlayCard, card.Id, null, Targeting.None);
            CompleteMagneticPlay(host);
            return;
        }

        if (card.Options.Count > 0)
        {
            ShowChooseOne(card.Card!, card.Options, option => BeginPlay(card, option));
            Render();
            return;
        }

        var position = card.Card!.Type == CardType.Minion ? slot ?? view.Me.Board.Count : (int?)null;
        _pending = new PendingAction(ActionKind.PlayCard, card.Id, null, card.Targeting) { Position = position };
        AfterPosition(); // a Battlecry with a target asks for it now (the click way)
    }

    private void EndDrag()
    {
        _magneticBeam.Clear();
        if (_drag?.Ghost is { } ghost && IsInstanceValid(ghost))
            ghost.QueueFree();
        foreach (var child in _floats.GetChildren())
        {
            if (child is CardFace { ZIndex: 50 } face)
                face.QueueFree();
        }

        _drag = null;
        _dragSlot = null;
        _dragMagneticTarget = null;
    }

    private Widget? _leaning;

    /// <summary>A minion on the board under the mouse leans a little towards it and rises.</summary>
    private void UpdateBoardLean()
    {
        Widget? hovered = null;
        if (!_animating && _drag is not { Dragging: true } && _mode != Mode.ChoosingTarget)
        {
            var mouse = GetGlobalMousePosition();
            foreach (var widget in _characterWidgets.Values)
            {
                if (widget is MinionWidget && IsInstanceValid(widget) && widget.GetGlobalRect().HasPoint(mouse))
                {
                    hovered = widget;
                    break;
                }
            }
        }

        if (_leaning is not null && _leaning != hovered && IsInstanceValid(_leaning))
        {
            _leaning.Rotation = 0;
            _leaning.Scale = Vector2.One;
        }

        _leaning = hovered;
        if (hovered is null)
            return;

        var rect = hovered.GetGlobalRect();
        var lean = Math.Clamp((GetGlobalMousePosition().X - rect.GetCenter().X) / (rect.Size.X / 2), -1f, 1f);
        hovered.PivotOffset = hovered.Size / 2;
        hovered.Rotation = Mathf.Lerp(hovered.Rotation, lean * 0.07f, 0.3f);
        hovered.Scale = hovered.Scale.Lerp(Vector2.One * 1.05f, 0.3f);
    }

    /// <summary>Our half of the table, where minions go.</summary>
    private static bool OverOurBoard(Vector2 mouse) =>
        mouse.X < TableWidth - 40 && mouse.Y > MiddleY - 40 && mouse.Y < MyHeroY - 60;

    /// <summary>The gap for a new minion: how many of the minions now on the board are left of the mouse.</summary>
    private static int SlotAt(int count, float x)
    {
        const float spacing = 146f;
        var width = count * spacing - (spacing - MinionWidget.TokenSize.X);
        var left = CenterX - width / 2;
        var slot = 0;
        for (var i = 0; i < count; i++)
        {
            if (left + i * spacing + MinionWidget.TokenSize.X / 2 < x)
                slot = i + 1;
        }

        return slot;
    }
}
