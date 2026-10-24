using BrewStone.Client.Ui;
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
    private double _sinceAimSent;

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

        ShowTheirAim();
        SendAim(aim, delta);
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

    private void SendAim(AimInfo? aim, double delta)
    {
        if (_config.Network is null)
            return;

        _sinceAimSent += delta;
        if (aim == _sentAim || (aim is not null && _sentAim is not null && _sinceAimSent < AimSendInterval))
            return;

        _connection.SendAim(aim);
        _sentAim = aim;
        _sinceAimSent = 0;
    }
}
