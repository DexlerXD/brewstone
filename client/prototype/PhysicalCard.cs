#nullable disable
using Godot;

namespace BrewStone.Card;

/// <summary>
/// This class handles the card in physical form, e. g. it's appearance, position, etc...
/// </summary>
public partial class PhysicalCard : StaticBody3D
{
	private bool _isMouseOver = false;
	private bool _isSnapped = false;

    public override void _MouseEnter()
    {
        _isMouseOver = true;
    }

    public override void _MouseExit()
    {
        _isMouseOver = false;
    }

	// Goofy ahh input code in the card itself
    public override void _Input(InputEvent @event)
    {
		
    }
}
