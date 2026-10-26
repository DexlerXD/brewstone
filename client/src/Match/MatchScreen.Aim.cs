using BrewStone.Client.Ui;
using BrewStone.Engine.Hosting;
using BrewStone.Net;
using Godot;

namespace BrewStone.Client.Match;

/// <summary>Targeting arrows: ours while choosing a target, and the other player's (network games).</summary>
public partial class MatchScreen
{
    private const double AimSendInterval = 0.05;

    private AimArrow _myArrow = null!;
    private AimArrow _theirArrow = null!;
    private AimInfo? _sentAim;
    private int? _sentHeld;
    private double _sinceAimSent;

    /// <summary>The character under the arrow, shown bigger (a target) or darker (not one).</summary>
    private Widget? _aimHovered;

    private void UpdateAim(double delta)
    {
        var aim = CurrentAim(out var from, out var to);
        if (aim is not null && from is { } start && to is { } end)
        {
            var color = aim.TargetId is null ? Palette.Targetable : aim.Valid ? Palette.Ready : Palette.Error;
            _myArrow.Show(start, end, color);
        }
        else
        {
            _myArrow.Hide();
        }

        HighlightAimed(aim);
        ShowTheirAim();
        ShowTheirHeldCard();
        SendAim(aim, HeldCard(), delta);
    }

    private Tween? _aimTween;

    /// <summary>A valid target under the arrow grows and glows; an invalid one goes dark.</summary>
    private void HighlightAimed(AimInfo? aim)
    {
        var hovered = aim?.TargetId is { } id && _characterWidgets.TryGetValue(id, out var widget) ? widget : null;
        if (hovered == _aimHovered)
            return;

        // A quick mouse leaves before the grow tween is done: stop it, or it grows the old target back.
        _aimTween?.Kill();
        _aimTween = null;
        if (_aimHovered is not null && IsInstanceValid(_aimHovered))
        {
            _aimHovered.Scale = Vector2.One;
            _aimHovered.Modulate = Colors.White;
            _aimHovered.ZIndex = 0;
            var stillTargetable = _pending is not null && _characterWidgets.FirstOrDefault(w => w.Value == _aimHovered).Key is var key
                                  && _pending.Targeting.Targets.Contains(key);
            _aimHovered.SetGlow(stillTargetable ? Palette.Targetable : null);
        }

        _aimHovered = hovered;
        if (hovered is null)
            return;

        hovered.PivotOffset = hovered.Size / 2;
        if (aim!.Valid)
        {
            hovered.ZIndex = 5;
            var tween = _aimTween = hovered.CreateTween();
            tween.TweenProperty(hovered, "scale", Vector2.One * 1.12f, 0.08).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            hovered.SetGlow(Palette.Selected);
        }
        else
        {
            hovered.Modulate = new Color(0.5f, 0.5f, 0.5f);
        }
    }

    /// <summary>The card we hold: the one picked to play, or else the one under the mouse.</summary>
    private int? HeldCard()
    {
        if (!CanAct && _pending is null)
            return null;
        if (_pending is { Kind: ActionKind.PlayCard } pending)
            return pending.SourceId;

        var mouse = GetGlobalMousePosition();
        foreach (var card in View?.Me.Hand ?? (IReadOnlyList<HandCardView>)Array.Empty<HandCardView>())
        {
            if (_handWidgets.TryGetValue(card.Id, out var widget) && IsInstanceValid(widget) && widget.GetGlobalRect().HasPoint(mouse))
                return card.Id;
        }

        return null;
    }

    /// <summary>The other player's held card rises a little out of their hand (it hangs down at the top).</summary>
    private void ShowTheirHeldCard()
    {
        var held = _connection.OpponentHeldCard;
        foreach (var (id, rest) in _opponentHandRest)
        {
            if (!_handWidgets.TryGetValue(id, out var widget) || !IsInstanceValid(widget) || _animating)
                continue;
            var target = id == held ? rest + new Vector2(0, 22) : rest;
            if (widget.Position != target)
                widget.Position = widget.Position.Lerp(target, 0.35f).DistanceTo(target) < 0.5f ? target : widget.Position.Lerp(target, 0.35f);
        }
    }

    /// <summary>Where we're aiming, if we are: from the attacker, the card being played or the Hero Power.</summary>
    private AimInfo? CurrentAim(out Vector2? from, out Vector2? to)
    {
        from = null;
        to = null;
        if (_mode != Mode.ChoosingTarget || _pending is not { } pending || _animating || _views is null)
            return null;

        Widget? source;
        AimSource kind;
        switch (pending.Kind)
        {
            case ActionKind.Attack:
                _characterWidgets.TryGetValue(pending.SourceId, out source);
                kind = AimSource.Character;
                break;
            case ActionKind.PlayCard:
                _handWidgets.TryGetValue(pending.SourceId, out source);
                kind = AimSource.HandCard;
                break;
            default:
                _powerWidgets.TryGetValue(_viewer, out source);
                kind = AimSource.HeroPower;
                break;
        }

        if (source is null || !IsInstanceValid(source))
            return null;

        var mouse = GetGlobalMousePosition();
        int? targetId = null;
        foreach (var (id, widget) in _characterWidgets)
        {
            if (IsInstanceValid(widget) && widget.GetGlobalRect().HasPoint(mouse))
            {
                targetId = id;
                break;
            }
        }

        var valid = targetId is { } hovered && pending.Targeting.Targets.Contains(hovered);
        from = source.GetGlobalRect().GetCenter();
        to = valid ? _characterWidgets[targetId!.Value].GetGlobalRect().GetCenter() : mouse;
        return new AimInfo(kind, pending.SourceId, targetId, MathF.Round(mouse.X), MathF.Round(mouse.Y), valid);
    }

    /// <summary>The other player's arrow, mirrored onto our side of the table.</summary>
    private void ShowTheirAim()
    {
        if (_connection.OpponentAim is not { } aim || _animating || View is not { } view)
        {
            _theirArrow.Hide();
            return;
        }

        Widget? source = aim.Source switch
        {
            AimSource.Character => _characterWidgets.GetValueOrDefault(aim.SourceId),
            AimSource.HandCard => _handWidgets.GetValueOrDefault(aim.SourceId),
            _ => _powerWidgets.GetValueOrDefault(view.Opponent.Index),
        };
        if (source is null || !IsInstanceValid(source))
        {
            _theirArrow.Hide();
            return;
        }

        // Their table is ours upside down: the same order left to right, the sides swapped.
        var to = aim.TargetId is { } id && _characterWidgets.TryGetValue(id, out var target) && IsInstanceValid(target)
            ? target.GetGlobalRect().GetCenter()
            : new Vector2(aim.X, 2 * MiddleY - aim.Y);
        _theirArrow.Show(source.GetGlobalRect().GetCenter(), to, aim.Valid ? new Color("ff5a3c") : new Color("ff8c2a"));
    }

    private void SendAim(AimInfo? aim, int? held, double delta)
    {
        if (_config.Network is null)
            return;

        _sinceAimSent += delta;
        if (aim == _sentAim && held == _sentHeld)
            return;
        if (aim is not null && _sentAim is not null && held == _sentHeld && _sinceAimSent < AimSendInterval)
            return;

        _connection.SendAim(aim, held);
        _sentAim = aim;
        _sentHeld = held;
        _sinceAimSent = 0;
    }
}
