using Godot;

namespace BrewStone.Client.Match;

/// <summary>Animated attraction preview; never receives mouse input or chooses a play target.</summary>
public partial class MagneticBeam : Control
{
    private Vector2 _from;
    private Vector2 _to;
    private float _strength;
    private float _phase;
    private bool _attached;

    public MagneticBeam()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        ZIndex = 40; // Below the dragged card, above the board.
        SetProcess(false);
    }

    public void ShowAttraction(Vector2 from, Vector2 to, float strength, bool attached)
    {
        (_from, _to, _strength, _attached) = (from, to, Mathf.Clamp(strength, 0, 1), attached);
        Visible = true;
        SetProcess(true);
        QueueRedraw();
    }

    public void Clear()
    {
        Visible = false;
        SetProcess(false);
    }

    public override void _Process(double delta)
    {
        _phase = (_phase + (float)delta * 1.4f) % 1f;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var distance = _from.DistanceTo(_to);
        if (distance < 4) return;
        var direction = (_to - _from) / distance;
        var normal = new Vector2(-direction.Y, direction.X);
        var color = _attached ? new Color(1f, 0.72f, 0.22f) : new Color(0.35f, 0.82f, 1f);
        var alpha = 0.25f + 0.65f * _strength;
        var pulse = 0.85f + 0.15f * Mathf.Sin(_phase * Mathf.Tau);
        DrawLine(_from, _to, color with { A = alpha * 0.15f }, 24 * pulse, true);
        DrawLine(_from, _to, color with { A = alpha * 0.4f }, 9 * pulse, true);
        DrawLine(_from, _to, new Color(1, 1, 1, alpha * 0.85f), 2, true);
        for (var i = 0; i < 5; i++)
        {
            var t = (_phase + i / 5f) % 1f;
            var point = _from.Lerp(_to, t) + normal * Mathf.Sin(t * Mathf.Tau * 2 + _phase * Mathf.Tau) * 5;
            DrawCircle(point, 2 + 3 * t, color with { A = alpha * Mathf.Sin(t * Mathf.Pi) });
        }
        DrawArc(_to, 18 + 5 * pulse, 0, Mathf.Tau, 32, color with { A = alpha }, 2, true);
    }
}
