using Godot;

namespace BrewStone.Client.Ui;

/// <summary>
/// One line of text drawn centered in its box, both ways, whatever the box's height. A Label
/// can't be lower than its line and grows downwards, so in a tiny box (the race plaque on a
/// card in hand, scaled down with the window) its text slid below the box.
/// </summary>
public partial class CenteredText : Control
{
    private readonly string _text;
    private readonly Font _font;
    private readonly int _size;
    private readonly Color _color;
    private readonly int _outline;

    public CenteredText(string text, Font? font, int size, Color color, int outline, Vector2 position, Vector2 boxSize)
    {
        _text = text;
        _font = font ?? ThemeDB.FallbackFont;
        _size = size;
        _color = color;
        _outline = outline;
        Position = position;
        Size = boxSize;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        var width = _font.GetStringSize(_text, HorizontalAlignment.Left, -1, _size).X;
        // Baseline so that the glyphs between ascent and descent are centered on the box.
        var baseline = new Vector2(
            (Size.X - width) / 2,
            (Size.Y + _font.GetAscent(_size) - _font.GetDescent(_size)) / 2);
        if (_outline > 0)
            DrawStringOutline(_font, baseline, _text, HorizontalAlignment.Left, -1, _size, _outline, Colors.Black);
        DrawString(_font, baseline, _text, HorizontalAlignment.Left, -1, _size, _color);
    }
}
