using BrewStone.Card;
using Godot;
using System;

namespace BrewStone.Player.Input;

public partial class PlayerInput : Node
{
	private const uint IGNORE_COLLISION_MASK = 0b0001; // Ignore layer 1

	// Singleton
	public static PlayerInput Instance { get; private set; }

	private Camera3D _mainCamera;

	public override void _Ready()
	{
		// Setup singleton for use
		Instance = this;

		var sceneTree = GetTree();
		_mainCamera = (Camera3D)sceneTree.GetFirstNodeInGroup("Camera");
	}

    public override void _Input(InputEvent @event)
    {
       
    }

    public Vector3 TryGetCardFromMouse()
	{
		if (_mainCamera == null)
			return Vector3.Zero;

		var screenMousePosition = GetViewport().GetMousePosition();

		// Form a raycast
		var origin = _mainCamera.ProjectRayOrigin(screenMousePosition);
		var worldMousePostion = origin + _mainCamera.ProjectRayNormal(screenMousePosition);

        return worldMousePostion;
	}


}
