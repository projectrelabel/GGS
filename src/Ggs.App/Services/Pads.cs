using Ggs.Emulation;
using SDL;
using static SDL.SDL3;

namespace Ggs.App.Services;

/// <summary>Game controllers, all of them together, as the buttons of one console.</summary>
public interface IPads : IDisposable
{
    /// <summary>What is held now, each time that changes. Raised on a background thread.</summary>
    event Action<Keys>? Held;
    /// <summary>What the controller is called and which of its buttons are 1 and 2, or null when the last one is unplugged. Raised on a background thread.</summary>
    event Action<string?>? Found;
    /// <summary>The name of a button that was just pressed, for choosing what it does. Raised on a background thread.</summary>
    event Action<string>? Pressed;
    void Start();
}

/// <summary>
/// Controllers through SDL, which knows Xbox, PlayStation, Nintendo and many others. One that it has no layout for,
/// as with most pads made to look like an old console's, is read by the order of its buttons.
/// </summary>
public sealed unsafe class Pads : IPads
{
    /// <summary>How far a stick has to lean, out of 32767, before it counts.</summary>
    private const int Lean = 12000;
    private const int LookEvery = 250, ReadEvery = 4; // in milliseconds
    private readonly Thread _thread;
    private readonly Dictionary<SDL_JoystickID, Pad> _pads = [];
    private readonly HashSet<SDL_JoystickID> _refused = [];
    private volatile bool _stop;
    private Keys _held;

    public event Action<Keys>? Held;
    public event Action<string?>? Found;
    public event Action<string>? Pressed;
    private readonly Buttons _chosen;

    public Pads(Buttons? chosen = null) => (_chosen, _thread) = (chosen ?? new(), new(Run) { IsBackground = true, Name = "Controllers" });
    public void Start() => _thread.Start();

    private void Run()
    {
        try
        {
            // The window belongs to Avalonia, so SDL has to listen without one, and without the kind of input that needs one.
            SDL_SetHint(SDL_HINT_JOYSTICK_ALLOW_BACKGROUND_EVENTS, "1");
            SDL_SetHint("SDL_JOYSTICK_THREAD", "1");
            SDL_SetHint("SDL_JOYSTICK_RAWINPUT", "0");
            SDL_SetHint(SDL_HINT_NO_SIGNAL_HANDLERS, "1");
            if (!SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD)) return;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { return; } // keys still work
        try
        {
            long looked = long.MinValue;
            while (!_stop)
            {
                SDL_UpdateGamepads();
                SDL_UpdateJoysticks();
                SDL_FlushEvents(0, uint.MaxValue); // nobody reads them, and they would pile up
                if (looked == long.MinValue || Environment.TickCount64 - looked >= LookEvery) { looked = Environment.TickCount64; Look(); }
                var held = Keys.None;
                foreach (var pad in _pads.Values) held |= pad.Read(_chosen, Pressed);
                if (held != _held) Held?.Invoke(_held = held);
                Thread.Sleep(ReadEvery);
            }
        }
        finally
        {
            foreach (var pad in _pads.Values) pad.Dispose();
            SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD);
        }
    }

    /// <summary>Finds what was plugged in or out.</summary>
    private void Look()
    {
        int count;
        var ids = SDL_GetJoysticks(&count);
        if (ids is null) return;
        var here = new HashSet<SDL_JoystickID>();
        for (int i = 0; i < count; i++) here.Add(ids[i]);
        SDL_free(ids);
        string? before = _pads.Values.FirstOrDefault()?.About;
        foreach (var gone in _pads.Keys.Where(id => !here.Contains(id)).ToList()) { _pads[gone].Dispose(); _pads.Remove(gone); }
        _refused.IntersectWith(here);
        foreach (var id in here)
        {
            if (_pads.ContainsKey(id) || _refused.Contains(id)) continue;
            if (Pad.Open(id, _chosen) is { } pad) _pads.Add(id, pad); else _refused.Add(id);
        }
        if (_pads.Values.FirstOrDefault()?.About is var now && now != before) Found?.Invoke(now);
    }

    public void Dispose()
    {
        _stop = true;
        if (_thread.IsAlive && Thread.CurrentThread != _thread) _thread.Join(1000);
    }

    private sealed class Pad : IDisposable
    {
        private readonly SDL_Gamepad* _known;
        private readonly SDL_Joystick* _plain;
        private readonly int _hats, _axes;
        private readonly string[] _names;
        private HashSet<string> _down = [];
        private bool _read;
        public string About { get; }

        /// <summary>The buttons that can be chosen, by the names they are saved with. The arrows always move.</summary>
        private static readonly Dictionary<string, (SDL_GamepadButton Button, string Words, Keys Usual)> Known = new()
        {
            ["south"] = (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_SOUTH, "the lower button", Keys.One), ["west"] = (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_WEST, "the left button", Keys.One),
            ["east"] = (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_EAST, "the right button", Keys.Two), ["north"] = (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_NORTH, "the upper button", Keys.Two),
            ["start"] = (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START, "Start", Keys.Start), ["back"] = (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_BACK, "Select", Keys.None),
            ["left-shoulder"] = (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_SHOULDER, "the left shoulder", Keys.None), ["right-shoulder"] = (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER, "the right shoulder", Keys.None),
            ["left-stick"] = (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_STICK, "the left stick pressed", Keys.None), ["right-stick"] = (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_STICK, "the right stick pressed", Keys.None),
        };

        private Pad(SDL_Gamepad* known, Buttons chosen)
        {
            _known = known;
            _names = [.. Known.Keys];
            string One(Keys button, params string[] usual) =>
                chosen.Controller.TryGetValue(button, out string? name) && Known.ContainsKey(name) ? Label(name)
                : usual.FirstOrDefault(u => !chosen.Controller.ContainsValue(u)) is { } free ? Label(free) : "nothing";
            About = $"{SDL_GetGamepadName(known) ?? "Controller"}: {One(Keys.One, "south", "west")} is 1, {One(Keys.Two, "east", "north")} is 2";
        }

        private Pad(SDL_Joystick* plain, Buttons chosen)
        {
            _plain = plain;
            _names = [.. Enumerable.Range(1, SDL_GetNumJoystickButtons(plain)).Select(n => $"#{n}")];
            (_hats, _axes) = (SDL_GetNumJoystickHats(plain), SDL_GetNumJoystickAxes(plain));
            bool usual = !chosen.Controller.Values.Any(_names.Contains);
            About = $"{SDL_GetJoystickName(plain) ?? "Controller"}: {(usual ? "its first two buttons are 1 and 2" : "with the buttons you chose")}";
        }

        /// <summary>Null for something that cannot be played with, such as a pedal, or that may not be opened.</summary>
        public static Pad? Open(SDL_JoystickID id, Buttons chosen)
        {
            if (SDL_IsGamepad(id)) return SDL_OpenGamepad(id) is var known && known is not null ? new(known, chosen) : null;
            var plain = SDL_OpenJoystick(id);
            if (plain is null) return null;
            if (SDL_GetNumJoystickButtons(plain) >= 2 && (SDL_GetNumJoystickAxes(plain) >= 2 || SDL_GetNumJoystickHats(plain) > 0)) return new(plain, chosen);
            SDL_CloseJoystick(plain);
            return null;
        }

        private string Label(string name) => SDL_GetGamepadButtonLabel(_known, Known[name].Button) switch
        {
            SDL_GamepadButtonLabel.SDL_GAMEPAD_BUTTON_LABEL_A => "A", SDL_GamepadButtonLabel.SDL_GAMEPAD_BUTTON_LABEL_B => "B",
            SDL_GamepadButtonLabel.SDL_GAMEPAD_BUTTON_LABEL_X => "X", SDL_GamepadButtonLabel.SDL_GAMEPAD_BUTTON_LABEL_Y => "Y",
            SDL_GamepadButtonLabel.SDL_GAMEPAD_BUTTON_LABEL_CROSS => "cross", SDL_GamepadButtonLabel.SDL_GAMEPAD_BUTTON_LABEL_CIRCLE => "circle",
            SDL_GamepadButtonLabel.SDL_GAMEPAD_BUTTON_LABEL_SQUARE => "square", SDL_GamepadButtonLabel.SDL_GAMEPAD_BUTTON_LABEL_TRIANGLE => "triangle",
            _ => Known[name].Words,
        };

        /// <summary>What a saved name means to people.</summary>
        public static string Words(string name) => Known.TryGetValue(name, out var k) ? char.ToUpperInvariant(k.Words[0]) + k.Words[1..] : name.StartsWith('#') ? "Button " + name[1..] : name;

        public Keys Read(Buttons chosen, Action<string>? pressed)
        {
            var keys = Keys.None;
            HashSet<string> down;
            if (_known is not null)
            {
                bool Down(SDL_GamepadButton b) => SDL_GetGamepadButton(_known, b);
                if (Down(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_UP)) keys |= Keys.Up;
                if (Down(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_DOWN)) keys |= Keys.Down;
                if (Down(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_LEFT)) keys |= Keys.Left;
                if (Down(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_RIGHT)) keys |= Keys.Right;
                keys |= Stick(SDL_GetGamepadAxis(_known, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX), SDL_GetGamepadAxis(_known, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY));
                down = [.. _names.Where(n => Down(Known[n].Button))];
                keys |= chosen.Held(down, n => Known[n].Usual, _names);
            }
            else
            {
                if (_hats > 0)
                {
                    int hat = SDL_GetJoystickHat(_plain, 0); // 1 up, 2 right, 4 down, 8 left
                    keys |= ((hat & 1) != 0 ? Keys.Up : 0) | ((hat & 2) != 0 ? Keys.Right : 0) | ((hat & 4) != 0 ? Keys.Down : 0) | ((hat & 8) != 0 ? Keys.Left : 0);
                }
                if (_axes >= 2) keys |= Stick(SDL_GetJoystickAxis(_plain, 0), SDL_GetJoystickAxis(_plain, 1));
                down = [.. _names.Where((_, i) => SDL_GetJoystickButton(_plain, i))];
                keys |= chosen.Held(down, n => ButtonOf(Array.IndexOf(_names, n), _names.Length), _names);
            }
            // A button that was already down when this began to listen was not pressed for it.
            if (_read && pressed is not null) foreach (string name in down) if (!_down.Contains(name)) pressed(name);
            (_down, _read) = (down, true);
            return Straight(keys);
        }

        public void Dispose()
        {
            if (_known is not null) SDL_CloseGamepad(_known);
            else SDL_CloseJoystick(_plain);
        }
    }

    /// <summary>What a button that was chosen is called.</summary>
    public static string WordsFor(string button) => Pad.Words(button);

    /// <summary>Which way a stick points, in eight directions.</summary>
    internal static Keys Stick(int x, int y)
    {
        if (Math.Sqrt((double)x * x + (double)y * y) < Lean) return Keys.None;
        // A little off straight is still straight: each of the eight has the same share of the circle.
        double slope = Math.Tan(Math.PI / 8);
        var keys = Keys.None;
        if (Math.Abs(x) > Math.Abs(y) * slope) keys |= x < 0 ? Keys.Left : Keys.Right;
        if (Math.Abs(y) > Math.Abs(x) * slope) keys |= y < 0 ? Keys.Up : Keys.Down;
        return keys;
    }

    /// <summary>On a pad that nothing is known about: the four in front take turns as 1 and 2, and Start is the last, as on nearly all of them.</summary>
    internal static Keys ButtonOf(int button, int count) =>
        button == count - 1 && count > 2 || button == 9 ? Keys.Start : button < Math.Min(4, count) ? button % 2 == 0 ? Keys.One : Keys.Two : Keys.None;

    /// <summary>A console's own pad cannot be pushed two opposite ways at once, and games do not expect it.</summary>
    internal static Keys Straight(Keys keys)
    {
        if (keys.HasFlag(Keys.Left | Keys.Right)) keys &= ~(Keys.Left | Keys.Right);
        if (keys.HasFlag(Keys.Up | Keys.Down)) keys &= ~(Keys.Up | Keys.Down);
        return keys;
    }
}
