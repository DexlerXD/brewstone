using Godot;

namespace BrewStone.Client.Match;

/// <summary>
/// A targeting arrow like Hearthstone's: a thick arc from the attacker (or the card being
/// played, or the Hero Power) to the mouse or the target under it, with a head at the end.
/// </summary>
public partial class AimArrow : Control
{
    private Vector2 _from;
    private Vector2 _to;
    private Color _color = new("ff8c2a");

    public AimArrow()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Size = new Vector2(1920, 1080);
    }

    public void Show(Vector2 from, Vector2 to, Color color)
    {
        if (Visible && from == _from && to == _to && color == _color)
            return;
        (_from, _to, _color) = (from, to, color);
        Visible = true;
        QueueRedraw();
    }

    public new void Hide()
    {
        if (Visible)
            Visible = false;
    }

    public override void _Draw()
    {
        var distance = _from.DistanceTo(_to);
        if (distance < 20)
            return;

        // A gentle arc bulging upwards, ending a little before the point (room for the head).
        var control = (_from + _to) / 2 + new Vector2(0, -Math.Min(160, distance * 0.25f));
        var points = new List<Vector2>();
        const int steps = 28;
        for (var i = 0; i <= steps; i++)
        {
            var t = i / (float)steps;
            var a = _from.Lerp(control, t);
            var b = control.Lerp(_to, t);
            points.Add(a.Lerp(b, t));
        }

        var end = points[^1];
        var direction = (end - points[^3]).Normalized();
        var headLength = 46f;
        var shaftEnd = end - direction * (headLength * 0.7f);
        var shaft = points.Where(p => (p - _from).Length() <= (shaftEnd - _from).Length()).ToList();
        shaft.Add(shaftEnd);

        // Segments like links of a chain, fading in from the source.
        for (var i = 1; i < shaft.Count; i++)
        {
            var alpha = Math.Clamp(i / (float)shaft.Count * 1.4f, 0.25f, 1f);
            DrawLine(shaft[i - 1], shaft[i], new Color(0, 0, 0, 0.75f * alpha), 22, antialiased: true);
            DrawLine(shaft[i - 1], shaft[i], _color with { A = alpha }, 14, antialiased: true);
        }

        var side = new Vector2(-direction.Y, direction.X);
        var tip = end;
        var back = end - direction * headLength;
        var head = new[] { tip, back + side * 26, back - side * 26 };
        var outline = new[] { tip + direction * 4, back + side * 31 - direction * 3, back - side * 31 - direction * 3 };
        DrawColoredPolygon(outline, new Color(0, 0, 0, 0.8f));
        DrawColoredPolygon(head, _color);
        DrawCircle(_from, 12, new Color(0, 0, 0, 0.6f));
        DrawCircle(_from, 8, _color);
    }
}
