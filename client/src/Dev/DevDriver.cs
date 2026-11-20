using System.Globalization;
using Godot;

namespace BrewStone.Client.Dev;

/// <summary>
/// Command line helpers for testing the client without touching it (smoke tests, bug reports).
/// Arguments go after "--" when starting Godot:
///
///   --quickstart            start a match from the saved menu settings right away
///   --data FILE             card data file (overrides the saved one and the format's build)
///   --format ID             format in the menu, or the format to host in (standard-2018-03, none)
///   --p1 KEY / --p2 KEY     decks: mage, warlock, warrior or a deck code
///   --mode bot|hotseat|bots bots = both players are bots
///   --animations normal|fast|off
///   --seed N
///   --click "T:X,Y;..."     left clicks at seconds T on window position X,Y ("rT:X,Y" = right click)
///   --move "T:X,Y;..."      moves the mouse at seconds T (hover, aiming arrows)
///   --drag "T:X,Y>X,Y;..."  presses at seconds T, drags over half a second, releases
///   --type "T:text;..."     types text at seconds T into the focused field
///   --shots "T;T;..."       screenshots at seconds T, saved as PREFIX-01.png, ...
///   --shot-prefix PATH      where screenshots go (default user://shot)
///   --quit-after T          exit after T seconds
/// </summary>
public partial class DevDriver : Node
{
    private static Dictionary<string, string>? _args;

    private readonly List<(double Time, Action Action)> _schedule = new();
    private double _time;

    public static IReadOnlyDictionary<string, string> Args => _args ??= Parse(OS.GetCmdlineUserArgs());

    public static string? Get(string name) => Args.GetValueOrDefault(name);

    public static bool Has(string name) => Args.ContainsKey(name);

    /// <summary>Adds the driver to the tree once, if any timed action was asked for.</summary>
    public static void Install(Node anyNode)
    {
        if (!Has("click") && !Has("move") && !Has("drag") && !Has("type") && !Has("shots") && !Has("quit-after"))
            return;
        var root = anyNode.GetTree().Root;
        if (root.HasNode(nameof(DevDriver)))
            return;
        root.CallDeferred(Node.MethodName.AddChild, new DevDriver { Name = nameof(DevDriver) });
    }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;

        foreach (var click in (Get("click") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var right = click.StartsWith('r');
            var parts = click.TrimStart('r').Split(':');
            var time = double.Parse(parts[0], CultureInfo.InvariantCulture);
            var xy = parts[1].Split(',');
            var position = new Vector2(float.Parse(xy[0], CultureInfo.InvariantCulture), float.Parse(xy[1], CultureInfo.InvariantCulture));
            _schedule.Add((time, () => Click(position, right ? MouseButton.Right : MouseButton.Left)));
        }

        foreach (var move in (Get("move") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = move.Split(':');
            var time = double.Parse(parts[0], CultureInfo.InvariantCulture);
            var xy = parts[1].Split(',');
            var position = new Vector2(float.Parse(xy[0], CultureInfo.InvariantCulture), float.Parse(xy[1], CultureInfo.InvariantCulture));
            _schedule.Add((time, () =>
            {
                GetViewport().WarpMouse(position);
                Input.ParseInputEvent(new InputEventMouseMotion { Position = position, GlobalPosition = position });
            }));
        }

        foreach (var drag in (Get("drag") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = drag.IndexOf(':');
            var time = double.Parse(drag[..colon], CultureInfo.InvariantCulture);
            var ends = drag[(colon + 1)..].Split('>').Select(Point).ToArray();
            var (from, to) = (ends[0], ends[1]);
            _schedule.Add((time, () => Mouse(from, MouseButton.Left, pressed: true)));
            for (var step = 1; step <= 10; step++)
            {
                var at = from.Lerp(to, step / 10f);
                _schedule.Add((time + step * 0.05, () => Move(at, MouseButton.Left)));
            }

            _schedule.Add((time + 0.6, () => Mouse(to, MouseButton.Left, pressed: false)));
        }

        foreach (var typing in (Get("type") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = typing.IndexOf(':');
            var time = double.Parse(typing[..colon], CultureInfo.InvariantCulture);
            var text = typing[(colon + 1)..];
            _schedule.Add((time, () => Type(text)));
        }

        var prefix = Get("shot-prefix") ?? "user://shot";
        var shot = 0;
        foreach (var time in (Get("shots") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var index = ++shot;
            _schedule.Add((double.Parse(time, CultureInfo.InvariantCulture), () => Screenshot($"{prefix}-{index:00}.png")));
        }

        if (Get("quit-after") is { } quit)
            _schedule.Add((double.Parse(quit, CultureInfo.InvariantCulture), () => GetTree().Quit()));

        _schedule.Sort((a, b) => a.Time.CompareTo(b.Time));
    }

    public override void _Process(double delta)
    {
        _time += delta;
        while (_schedule.Count > 0 && _schedule[0].Time <= _time)
        {
            var (_, action) = _schedule[0];
            _schedule.RemoveAt(0);
            action();
        }
    }

    private static Vector2 Point(string xy)
    {
        var parts = xy.Split(',');
        return new Vector2(float.Parse(parts[0], CultureInfo.InvariantCulture), float.Parse(parts[1], CultureInfo.InvariantCulture));
    }

    private void Move(Vector2 position, MouseButton held)
    {
        GetViewport().WarpMouse(position);
        Input.ParseInputEvent(new InputEventMouseMotion
        {
            Position = position,
            GlobalPosition = position,
            ButtonMask = held == MouseButton.Left ? MouseButtonMask.Left : 0,
        });
    }

    private void Mouse(Vector2 position, MouseButton button, bool pressed)
    {
        GetViewport().WarpMouse(position);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = position, GlobalPosition = position });
        Input.ParseInputEvent(new InputEventMouseButton
        {
            Position = position,
            GlobalPosition = position,
            ButtonIndex = button,
            Pressed = pressed,
        });
    }

    private void Click(Vector2 position, MouseButton button)
    {
        var motion = new InputEventMouseMotion { Position = position, GlobalPosition = position };
        Input.ParseInputEvent(motion);
        foreach (var pressed in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventMouseButton
            {
                Position = position,
                GlobalPosition = position,
                ButtonIndex = button,
                Pressed = pressed,
            });
        }
    }

    /// <summary>Types text; a leading "~" first selects everything in the field so it gets replaced.</summary>
    private static void Type(string text)
    {
        if (text.StartsWith('~'))
        {
            text = text[1..];
            foreach (var pressed in new[] { true, false })
                Input.ParseInputEvent(new InputEventKey { Pressed = pressed, Keycode = Key.A, CtrlPressed = true });
        }

        foreach (var c in text)
        {
            foreach (var pressed in new[] { true, false })
                Input.ParseInputEvent(new InputEventKey { Pressed = pressed, Unicode = c });
        }
    }

    private void Screenshot(string path)
    {
        var image = GetViewport().GetTexture().GetImage();
        var error = image.SavePng(path);
        GD.Print($"Screenshot {ProjectSettings.GlobalizePath(path)}: {error}");
    }

    private static Dictionary<string, string> Parse(string[] args)
    {
        var result = new Dictionary<string, string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal))
                continue;
            var name = args[i][2..];
            var hasValue = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal);
            result[name] = hasValue ? args[++i] : "true";
        }

        return result;
    }
}
