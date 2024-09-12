using Godot;
using System;

namespace BrewStone.Player.Input;

public partial class PlayerInput : Node
{
	// Singleton
	public static PlayerInput Instance { get; private set; }

	private Camera3D _mainCamera;

	public override void _Ready()
	{
		// Setup singleton for use
		Instance = this;

		_mainCamera = GetNode<Camera3D>("%MainCamera");
	}

	public Vector3 GetWorldMousePosition()
	{
		var position2D = GetViewport().GetMousePosition();
		var dropPlane  = new Plane(new Vector3(0, 0, 10), 5);
		var position3D = dropPlane.IntersectsRay(_mainCamera.ProjectRayOrigin(position2D),
												 _mainCamera.ProjectRayNormal(position2D));
		
		return position3D.Value;
	}
}
