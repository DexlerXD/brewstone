using BrewStone.Card;
using Godot;
using System.Diagnostics.CodeAnalysis;

namespace BrewStone.Player.Input;

public partial class PlayerInput : Node
{
	private const uint IGNORE_COLLISION_MASK = 0b0001; // Ignore layer 1

    private Camera3D _mainCamera;

    // A card, that is currently held
    private PhysicalCard _heldCard;

    // Singleton
    public static PlayerInput Instance { get; private set; }

	public override void _Ready()
	{
		// Setup singleton for use
		Instance = this;

		var sceneTree = GetTree();
		_mainCamera = (Camera3D)sceneTree.GetFirstNodeInGroup("Camera");
	}

    public override void _Input(InputEvent @event)
    {
        // Simple function to move and snap card for now.
        // Will be heavy reworked later.
        if (!TryGetCardFromMouse(out var card))
            return;

        switch (@event)
        {
            case InputEventMouseButton mouseButton:
                if (!mouseButton.Pressed ||
                    mouseButton.ButtonIndex != MouseButton.Left)
                    break;

                _heldCard = _heldCard == null ? card : null;
                break;
            case InputEventMouseMotion mouseMotion:
                if (_heldCard == null)
                    break;

                var mousePosition = GetCursorWorldPosition(out _);
                if (mousePosition != Vector3.Zero)
                {
                    // We don't want to move card by y for now
                    var newPosition = new Vector3(mousePosition.X, _heldCard.Position.Y, mousePosition.Z);
                    _heldCard.Position = newPosition;
                }
                break;
        }
    }

    /// <summary>
    /// Gets the card on the position of the mouse cursor.
    /// </summary>
    /// <param name="_card">The card itself.</param>
    /// <returns>false if the card is null, true otherwise</returns>
    public bool TryGetCardFromMouse([NotNullWhen(true)] out PhysicalCard _card)
	{
        _card = null;
		if (_mainCamera == null)
			return false;

        // Form a raycast
        var cursosPosition = GetCursorWorldPosition(out var origin);
        var raycast = PhysicsRayQueryParameters3D.Create(origin, cursosPosition, IGNORE_COLLISION_MASK);

        // Do an actual cast
        var worldState = _mainCamera.GetWorld3D().DirectSpaceState;
        var castResult = worldState.IntersectRay(raycast);

        // Get collided card (if any)
        if (!castResult.TryGetValue("collider", out var collider))
            return false;

        var card = collider.AsGodotObject();
        if (card is not PhysicalCard)
            return false;
        
        _card = (PhysicalCard)card;
        return true;
	}

    /// <summary>
    /// Gets world position of the mouse cursor.
    /// </summary>
    /// <param name="origin">Origin of the raycast (screen).</param>
    public Vector3 GetCursorWorldPosition(out Vector3 origin)
    {
        if (_mainCamera == null)
        {
            origin = Vector3.Zero;
            return Vector3.Zero;
        }

        var screenMousePosition = GetViewport().GetMousePosition();

        origin = _mainCamera.ProjectRayOrigin(screenMousePosition);
        var worldMousePostion = origin + _mainCamera.ProjectRayNormal(screenMousePosition);

        return worldMousePostion;
    }


}
