using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.Core;
using Ggs.Core.Editing;
using Keys = Ggs.Emulation.Keys;
using SDL;
using static SDL.SDL3;

namespace Ggs.App.Tests;

/// <summary>Game controllers: through SDL itself with a controller that SDL makes up, and in the play window with one of our own.</summary>
public class PadTests
{
    [Theory]
    [InlineData(0, 0, Keys.None)]
    [InlineData(9000, -7000, Keys.None)] // a worn stick that does not come back to the middle
    [InlineData(20000, 3000, Keys.Right)]
    [InlineData(-32768, 0, Keys.Left)]
    [InlineData(4000, -30000, Keys.Up)]
    [InlineData(-20000, 20000, Keys.Left | Keys.Down)]
    public void A_stick_points_in_eight_ways(int x, int y, Keys expected) => Assert.Equal(expected, Pads.Stick(x, y));

    [Fact]
    public void An_unknown_pad_goes_by_the_order_of_its_buttons()
    {
        Assert.Equal([Keys.One, Keys.Two], Enumerable.Range(0, 2).Select(i => Pads.ButtonOf(i, 2)));
        Assert.Equal([Keys.One, Keys.Two, Keys.Start], Enumerable.Range(0, 3).Select(i => Pads.ButtonOf(i, 3)));
        Assert.Equal((Keys.None, Keys.Start), (Pads.ButtonOf(8, 10), Pads.ButtonOf(9, 10)));
        Assert.Equal(Keys.Up, Pads.Straight(Keys.Up | Keys.Left | Keys.Right));
    }

    private static unsafe SDL_JoystickID PlugIn(string name, SDL_JoystickType type, int buttons, int axes, int hats)
    {
        var text = Marshal.StringToCoTaskMemUTF8(name);
        try
        {
            var made = new SDL_VirtualJoystickDesc { version = (uint)sizeof(SDL_VirtualJoystickDesc), type = (ushort)type, nbuttons = (ushort)buttons, naxes = (ushort)axes, nhats = (ushort)hats, name = (byte*)text };
            return SDL_AttachVirtualJoystick(&made);
        }
        finally { Marshal.FreeCoTaskMem(text); }
    }

    [Fact]
    public async Task Controllers_are_found_read_and_missed()
    {
        var (held, found) = (new System.Collections.Concurrent.ConcurrentQueue<Keys>(), new System.Collections.Concurrent.ConcurrentQueue<string?>());
        async Task Wait(Func<bool> done, string what)
        {
            var until = DateTime.UtcNow.AddSeconds(10);
            while (!done()) { Assert.True(DateTime.UtcNow < until, $"Waited too long for {what}. Held: {string.Join("; ", held)}. Found: {string.Join("; ", found)}. {SDL_GetError()}"); await Task.Delay(10, TestContext.Current.CancellationToken); }
        }
        using var pads = new Pads();
        pads.Held += held.Enqueue;
        pads.Found += found.Enqueue;
        Assert.True(SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD), SDL_GetError());
        try
        {
            pads.Start();
            // One that SDL knows the layout of. Its buttons and axes are in the order of SDL's own lists.
            var known = PlugIn("Test pad", SDL_JoystickType.SDL_JOYSTICK_TYPE_GAMEPAD, (int)SDL_GamepadButton.SDL_GAMEPAD_BUTTON_COUNT, (int)SDL_GamepadAxis.SDL_GAMEPAD_AXIS_COUNT, 0);
            Assert.True(known != 0, SDL_GetError());
            await Wait(() => found.LastOrDefault()?.Contains("is 1") == true, "the controller");
            Assert.StartsWith("Test pad: ", found.Last());
            foreach (var (button, key) in new[]
            {
                (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_SOUTH, Keys.One), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_EAST, Keys.Two), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START, Keys.Start),
                (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_UP, Keys.Up), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_LEFT, Keys.Left),
            })
            {
                Set(known, (int)button, true);
                await Wait(() => held.LastOrDefault() == key, $"{key}");
                Set(known, (int)button, false);
                await Wait(() => held.LastOrDefault() == Keys.None, $"{key} to be let go");
            }
            Lean(known, 0, 30000);
            await Wait(() => held.LastOrDefault() == Keys.Right, "the stick");
            // Pulled out while it is held: nothing may stay pressed.
            SDL_DetachVirtualJoystick(known);
            await Wait(() => held.LastOrDefault() == Keys.None && found.LastOrDefault() is null, "it to be gone");

            var plain = PlugIn("Old style pad", SDL_JoystickType.SDL_JOYSTICK_TYPE_ARCADE_STICK, 10, 2, 0);
            await Wait(() => found.LastOrDefault()?.Contains("Old style pad") == true, "the plain pad");
            Lean(plain, 1, 32767);
            await Wait(() => held.LastOrDefault() == Keys.Down, "its arrows");
            Set(plain, 1, true);
            await Wait(() => held.LastOrDefault() == (Keys.Down | Keys.Two), "its second button");
            SDL_DetachVirtualJoystick(plain);
            await Wait(() => held.LastOrDefault() == Keys.None, "it to be gone");
        }
        finally { pads.Dispose(); SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD); }

        static unsafe void Set(SDL_JoystickID id, int button, bool down) { var j = SDL_OpenJoystick(id); Assert.True(SDL_SetJoystickVirtualButton(j, button, down), SDL_GetError()); SDL_CloseJoystick(j); }
        static unsafe void Lean(SDL_JoystickID id, int axis, short to) { var j = SDL_OpenJoystick(id); Assert.True(SDL_SetJoystickVirtualAxis(j, axis, to), SDL_GetError()); SDL_CloseJoystick(j); }
    }

    private sealed class Hand : IPads
    {
        public event Action<Keys>? Held;
        public event Action<string?>? Found;
        public event Action<string>? Pressed;
        public void Push(string button) => Pressed?.Invoke(button);
        public bool Listening { get; private set; }
        public void Start() => Listening = true;
        public void Dispose() => Listening = false;
        public void Hold(Keys keys) => Held?.Invoke(keys);
        public void Find(string? about) => Found?.Invoke(about);
    }

    [AvaloniaFact]
    public async Task A_controller_plays_the_game()
    {
        var hand = new Hand();
        await using var desk = await Desk.OpenAsync(pads: () => hand);
        desk.Press(Key.F5);
        await desk.WaitAsync(() => desk.Window.PlayWindow is { Frames: > 60 }, "the game", 120);
        var play = desk.Window.PlayWindow!;
        Assert.True(hand.Listening);
        string keys = play.Hint;
        hand.Find("Test pad: A is 1, B is 2");
        desk.Settle();
        Assert.Equal("Test pad: A is 1, B is 2", play.Hint);
        Shots.Save(play, "play-controller");

        (int X, int Y) at = default;
        play.Looked += inside => at = (inside.X, inside.Y);
        await desk.WaitAsync(() => at != default, "the player");
        var from = at;
        hand.Hold(Keys.Right);
        await desk.WaitAsync(() => at.X >= from.X + 8, "the player to walk");
        // Letting go of a key does not let go of the controller, and the other way round.
        play.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.None, null);
        await desk.WaitAsync(() => at.Y >= from.Y + 4, "the player to go down");
        play.KeyRelease(Key.Down, RawInputModifiers.None, PhysicalKey.None, null);
        int x = at.X;
        await desk.WaitAsync(() => at.X >= x + 8, "the player to go on");
        hand.Hold(Keys.None);
        hand.Find(null);
        desk.Settle();
        Assert.Equal(keys, play.Hint);
        play.Close();
        desk.Settle();
        Assert.False(hand.Listening);
    }

    [AvaloniaFact]
    public async Task The_previous_picture_shows_while_drawing()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Press(Key.D2, RawInputModifiers.Control);
        var art = desk.Studio.Art;
        var canvas = desk.Get<ArtCanvas>();
        desk.Shot("previous-off");
        Assert.DoesNotContain("behind", art.CountText);
        art.AnimationIndex = art.AnimationNames.ToList().FindIndex(n => n.StartsWith("down"));
        art.Step = 1;
        desk.Settle();
        desk.Click(desk.Get<Avalonia.Controls.Primitives.ToggleButton>("PreviousButton"));
        Assert.True(desk.Studio.Settings.SeePrevious);
        Assert.Equal(art.Steps[0].Index, art.Previous!.Value.Index);
        Assert.Contains($"with frame {art.Steps[0].Index + 1} behind it", art.CountText);
        // A frame with nothing on it yet shows only the one before.
        art.Add(copy: false);
        desk.Settle();
        Assert.Equal(art.Index - 1, art.Previous!.Value.Index);
        desk.Shot("previous-on");
        canvas.Focus();
        desk.Press(Key.O);
        Assert.False(art.SeesPrevious);

        // A mirrored step shows the one before it turned the same way.
        var pixels = art.PixelsOf(0);
        desk.Studio.Edit("Test", p => p.EditSprite(art.Id, s => s with { Animations = s.Animations.SetItem("left", [new(0), new(1, FlipX: true)]) }));
        art.AnimationIndex = art.AnimationNames.ToList().FindIndex(n => n.StartsWith("left"));
        art.Step = 1;
        Assert.Equal(new Cell(0, FlipX: true), art.Previous);
        Assert.Equal(TileConverter.Flip(pixels, 16, true, false), art.PreviousPixels);

        // Tiles follow the pictures they move through, and other tiles have nothing before them.
        art.Open(desk.Rooms.Room.Tileset, true, 1);
        Assert.Null(art.Previous);
        art.AddPicture();
        Assert.Equal(2, art.Previous!.Value.Index); // the last before the first
        art.Index = 2;
        Assert.Equal(1, art.Previous!.Value.Index);
        art.SeesPrevious = true;
        art.Edit("Test", (p, w) => ArtEdit.Draw(p, w, [(2, 2), (3, 3), (4, 4)], 5));
        desk.Settle();
        desk.Shot("previous-tile");
    }
}
