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

    public Pads() => _thread = new(Run) { IsBackground = true, Name = "Controllers" };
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
                foreach (var pad in _pads.Values) held |= pad.Read();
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
            if (Pad.Open(id) is { } pad) _pads.Add(id, pad); else _refused.Add(id);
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
        private readonly int _buttons, _hats, _axes;
        public string About { get; }

        private Pad(SDL_Gamepad* known)
        {
            _known = known;
            About = $"{SDL_GetGamepadName(known) ?? "Controller"}: {Label(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_SOUTH, "the lower button")} is 1, {Label(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_EAST, "the right button")} is 2";
        }

        private Pad(SDL_Joystick* plain)
        {
            _plain = plain;
            (_buttons, _hats, _axes) = (SDL_GetNumJoystickButtons(plain), SDL_GetNumJoystickHats(plain), SDL_GetNumJoystickAxes(plain));
            About = $"{SDL_GetJoystickName(plain) ?? "Controller"}: its first two buttons are 1 and 2";
        }

        /// <summary>Null for something that cannot be played with, such as a pedal, or that may not be opened.</summary>
        public static Pad? Open(SDL_JoystickID id)
        {
            if (SDL_IsGamepad(id)) return SDL_OpenGamepad(id) is var known && known is not null ? new(known) : null;
            var plain = SDL_OpenJoystick(id);
            if (plain is null) return null;
            if (SDL_GetNumJoystickButtons(plain) >= 2 && (SDL_GetNumJoystickAxes(plain) >= 2 || SDL_GetNumJoystickHats(plain) > 0)) return new(plain);
            SDL_CloseJoystick(plain);
            return null;
        }

        private string Label(SDL_GamepadButton button, string otherwise) => SDL_GetGamepadButtonLabel(_known, button) switch
        {
            SDL_GamepadButtonLabel.SDL_GAMEPAD_BUTTON_LABEL_A => "A", SDL_GamepadButtonLabel.SDL_GAMEPAD_BUTTON_LABEL_B => "B",
            SDL_GamepadButtonLabel.SDL_GAMEPAD_BUTTON_LABEL_X => "X", SDL_GamepadButtonLabel.SDL_GAMEPAD_BUTTON_LABEL_Y => "Y",
            SDL_GamepadButtonLabel.SDL_GAMEPAD_BUTTON_LABEL_CROSS => "cross", SDL_GamepadButtonLabel.SDL_GAMEPAD_BUTTON_LABEL_CIRCLE => "circle",
            _ => otherwise,
        };

        public Keys Read()
        {
            var keys = Keys.None;
            if (_known is not null)
            {
                bool Down(SDL_GamepadButton b) => SDL_GetGamepadButton(_known, b);
                if (Down(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_UP)) keys |= Keys.Up;
                if (Down(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_DOWN)) keys |= Keys.Down;
                if (Down(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_LEFT)) keys |= Keys.Left;
                if (Down(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_RIGHT)) keys |= Keys.Right;
                if (Down(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_SOUTH) || Down(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_WEST)) keys |= Keys.One;
                if (Down(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_EAST) || Down(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_NORTH)) keys |= Keys.Two;
                if (Down(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START)) keys |= Keys.Start;
                return Straight(keys | Stick(SDL_GetGamepadAxis(_known, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX), SDL_GetGamepadAxis(_known, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY)));
            }
            if (_hats > 0)
            {
                int hat = SDL_GetJoystickHat(_plain, 0); // 1 up, 2 right, 4 down, 8 left
                keys |= ((hat & 1) != 0 ? Keys.Up : 0) | ((hat & 2) != 0 ? Keys.Right : 0) | ((hat & 4) != 0 ? Keys.Down : 0) | ((hat & 8) != 0 ? Keys.Left : 0);
            }
            if (_axes >= 2) keys |= Stick(SDL_GetJoystickAxis(_plain, 0), SDL_GetJoystickAxis(_plain, 1));
            for (int i = 0; i < _buttons; i++) if (SDL_GetJoystickButton(_plain, i)) keys |= ButtonOf(i, _buttons);
            return Straight(keys);
        }

        public void Dispose()
        {
            if (_known is not null) SDL_CloseGamepad(_known);
            else SDL_CloseJoystick(_plain);
        }
    }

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
