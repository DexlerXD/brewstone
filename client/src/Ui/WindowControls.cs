using Godot;

namespace BrewStone.Client.Ui;

/// <summary>
/// Autoload: the window starts maximized (project setting), so on Windows it stays above the
/// taskbar instead of a 1920×1080 window running under it; F11 or Alt+Enter toggles fullscreen.
/// </summary>
public partial class WindowControls : Node
{
    public override void _Ready()
    {
        // A window restored from maximized still mustn't be bigger than the screen's free area.
        var window = GetWindow();
        var usable = DisplayServer.ScreenGetUsableRect(window.CurrentScreen);
        if (window.Mode == Window.ModeEnum.Windowed && (window.Size.X > usable.Size.X || window.Size.Y > usable.Size.Y))
            window.Mode = Window.ModeEnum.Maximized;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
            return;
        if (key.Keycode != Key.F11 && !(key.Keycode == Key.Enter && key.AltPressed))
            return;

        var window = GetWindow();
        window.Mode = window.Mode == Window.ModeEnum.Fullscreen ? Window.ModeEnum.Maximized : Window.ModeEnum.Fullscreen;
        GetViewport().SetInputAsHandled();
    }
}
