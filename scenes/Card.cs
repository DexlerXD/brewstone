using BrewStone.Player.Input;
using Godot;
using System;

namespace BrewStone.Card;

public partial class Card : StaticBody3D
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

    public override void _Input(InputEvent @event)
    {
        // if (!_isMouseOver ||
		// 	@event is not InputEventMouseButton mouseButton ||
		// 	!mouseButton.Pressed ||
		// 	mouseButton.ButtonIndex != MouseButton.Left)
		// return;
		
		switch (@event)
		{
			case InputEventMouseButton mouseButton:
				if (!mouseButton.Pressed ||
					mouseButton.ButtonIndex != MouseButton.Left)
					break;

				_isSnapped = !_isSnapped;
				break;
			case InputEventMouseMotion mouseMotion:
				if (!_isSnapped)
					break;
				
				var newPosition = PlayerInput.Instance.GetWorldMousePosition();
				Position = newPosition;
				break;
		}
    }
}
