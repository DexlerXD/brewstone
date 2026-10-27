using Godot;

namespace BrewStone.Client.Ui;

/// <summary>
/// Shows a control (a card) as a picture that can lean in 3D, like cards in Hearthstone leaning
/// towards the mouse: the card is drawn into its own viewport, which is shown with a
/// perspective shader. <see cref="Lean"/> sets where it leans.
/// </summary>
public partial class TiltView : Control
{
    /// <summary>Drawn larger than shown, so the text stays sharp.</summary>
    private const float Oversample = 1.5f;

    private static Shader? _shader;
    private readonly ShaderMaterial _material;
    private Vector2 _lean;
    private Vector2 _target;

    private TiltView(Control content)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Size = content.Size;

        var viewport = new SubViewport
        {
            Size = (Vector2I)(content.Size * Oversample).Ceil(),
            TransparentBg = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Linear,
        };
        content.Position = Vector2.Zero;
        content.Scale = Vector2.One * Oversample;
        viewport.AddChild(content);
        AddChild(viewport);

        _material = new ShaderMaterial { Shader = _shader ??= GD.Load<Shader>("res://assets/shaders/tilt.gdshader") };
        var picture = new TextureRect
        {
            Texture = viewport.GetTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = content.Size,
            Material = _material,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(picture);
    }

    /// <summary>Puts <paramref name="content"/> into a tilt view in its place (or returns the view if it had no parent).</summary>
    public static TiltView Wrap(Control content)
    {
        var parent = content.GetParent();
        var index = content.GetIndex();
        var position = content.Position;
        parent?.RemoveChild(content);
        var view = new TiltView(content) { Position = position };
        if (parent is not null)
        {
            parent.AddChild(view);
            parent.MoveChild(view, index);
        }

        return view;
    }

    /// <summary>Where to lean: -1..1 on each axis (right/down leans that side away).</summary>
    public void Lean(Vector2 towards) => _target = towards.Clamp(-Vector2.One, Vector2.One);

    public override void _Process(double delta)
    {
        _lean = _lean.Lerp(_target, (float)Math.Min(1, delta * 10));
        _material.SetShaderParameter("y_rot", _lean.X * 14f);
        _material.SetShaderParameter("x_rot", -_lean.Y * 14f);
    }
}
