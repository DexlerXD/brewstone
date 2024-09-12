using BrewStone.Player.Input;
using Godot;
using System;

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
		switch (@event)
		{
			case InputEventMouseButton mouseButton:
				if (!_isMouseOver ||
					!mouseButton.Pressed ||
					mouseButton.ButtonIndex != MouseButton.Left)
					break;

				_isSnapped = !_isSnapped;
				break;
			case InputEventMouseMotion mouseMotion:
				if (!_isSnapped)
					break;
				
				var mousePosition = PlayerInput.Instance.TryGetCardFromMouse();
				if (mousePosition != Vector3.Zero)
				{
					// We don't want to move card by y for now
					var newPosition = new Vector3(mousePosition.X, Position.Y, mousePosition.Z);
					Position = newPosition;
				}
				break;
		}
    }
}
