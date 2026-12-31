using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.App.Views;
using Ggs.Core;
using Ggs.Core.Editing;
using Ggs.Emulation;
using Button = Avalonia.Controls.Button;

namespace Ggs.App.Tests;

/// <summary>Copying things, names, saving by itself, and keys of one's own.</summary>
public class HandyTests
{
    private static async Task<Desk> WithCrateAsync(Action<AppSettings>? settings = null)
    {
        var desk = await Desk.OpenAsync(settings);
        desk.Studio.Edit("things", p =>
        {
            string sprite = p.Settings.Player.Sprite;
            return (p with { Objects = p.Objects.SetItem("crate", new("Crate", sprite, Pushable: true)) })
                .EditRoom(p.Settings.Player.Room, r => r with { Objects = [new("Crate", "crate", 4, 4)], Triggers = [new("Plate", 8, 4, 2, 2)] });
        });
        desk.Rooms.Layer = Layer.Objects;
        desk.Settle();
        return desk;
    }

    [AvaloniaFact]
    public async Task Objects_and_areas_are_copied_to_the_mouse_and_to_other_rooms()
    {
        await using var desk = await WithCrateAsync();
        desk.Click(desk.Canvas, desk.Canvas.CentreOf(4, 4));
        Assert.Equal(new ObjectChoice(Thing.Object, 0), desk.Rooms.Chosen);
        desk.Press(Key.C, RawInputModifiers.Control);
        desk.Window.MouseMove(desk.At(desk.Canvas, desk.Canvas.CentreOf(10, 9)));
        desk.Press(Key.V, RawInputModifiers.Control);
        await desk.WaitAsync(() => desk.Rooms.Room.Objects.Length == 2, "the copy");
        Assert.Equal(("Crate 2", 10, 9), (desk.Rooms.Room.Objects[1].Name, desk.Rooms.Room.Objects[1].X, desk.Rooms.Room.Objects[1].Y));
        Assert.Equal(new ObjectChoice(Thing.Object, 1), desk.Rooms.Chosen);
        desk.Shot("copy-object");

        desk.Click(desk.Canvas, desk.Canvas.CentreOf(8, 4));
        Assert.Equal(Thing.Area, desk.Rooms.Chosen.Thing);
        desk.Press(Key.C, RawInputModifiers.Control);
        string other = desk.Studio.Project.Rooms.Keys.First(r => r != desk.Rooms.RoomId);
        desk.Rooms.Open(other);
        desk.Settle();
        desk.Press(Key.V, RawInputModifiers.Control);
        await desk.WaitAsync(() => desk.Rooms.Room.Triggers.Any(t => t.Name == "Plate"), "the area in the other room");
        desk.Press(Key.Z, RawInputModifiers.Control);
        Assert.Empty(desk.Rooms.Room.Triggers);

        // A full room says so instead.
        desk.Studio.Edit("fill", p => p.EditRoom(other, r => r with { Objects = [.. Enumerable.Range(1, Validator.ObjectsPerRoom).Select(i => new PlacedObject($"Crate {i}", "crate", 2, 2))] }));
        var picker = new Picker(desk.Window);
        desk.Studio.Shell = picker;
        desk.Rooms.Chosen = new(Thing.Object, 0);
        await desk.Rooms.CopyAsync();
        await desk.Rooms.PasteAsync();
        Assert.Equal(Validator.ObjectsPerRoom, desk.Rooms.Room.Objects.Length);
        Assert.Contains(picker.Told, t => t.Contains("full", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task Events_and_rules_are_copied()
    {
        await using var desk = await WithCrateAsync();
        var picker = new Picker(desk.Window);
        desk.Studio.Shell = picker;
        string room = desk.Rooms.RoomId, other = desk.Studio.Project.Rooms.Keys.First(r => r != room);
        desk.Rooms.Chosen = new(Thing.Object, 0);
        desk.Rooms.MakeEvent();
        desk.Settle();
        string first = desk.Studio.Events.SheetId!;
        int events = desk.Studio.Project.Events.Count;
        Assert.False(desk.Studio.Events.CanPaste);
        desk.Click(desk.Button("Copy event"));
        desk.Click(desk.Button("Paste event"));
        await desk.WaitAsync(() => desk.Studio.Project.Events.Count == events + 1, "the copy");
        var copy = desk.Studio.Events.Sheet!;
        Assert.NotEqual(first, desk.Studio.Events.SheetId);
        Assert.Equal(room, copy.Room);
        Assert.Equal(desk.Studio.Project.Events[first].Rules, copy.Rules);

        // A rule, by the button on its card.
        desk.Click(desk.Window.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && ToolTip.GetTip(b) as string == "Copy this rule"));
        desk.Shot("copy-rule");
        desk.Click(desk.Get<Button>("PasteRule"));
        await desk.WaitAsync(() => desk.Studio.Events.Sheet!.Rules.Length == 2, "the rule");

        // Into another room, where the crate is not.
        await desk.Studio.Events.CopySheetAsync();
        desk.Rooms.Open(other);
        await desk.Rooms.PasteAsync();
        desk.Settle();
        Assert.Equal((other, "Crate 3"), (desk.Studio.Events.Sheet!.Room, desk.Studio.Events.Sheet.Name));
        Assert.Contains(picker.Told, t => t.Contains("has no \"Crate\"", StringComparison.Ordinal));
        desk.Shot("copy-event");
    }

    [AvaloniaFact]
    public async Task Sprites_and_tiles_get_other_names()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Studio.Section = Section.Sprites;
        desk.Settle();
        string old = desk.Studio.Project.Settings.Player.Sprite;
        desk.Studio.Art.Open(old, false);
        var name = desk.Get<TextBox>("ArtName");
        Assert.Equal(old, name.Text);
        desk.Click(name);
        name.SelectAll();
        desk.Type("Night Watch");
        desk.Shot("rename-sprite");
        desk.Press(Key.Enter);
        Assert.Equal("night-watch", desk.Studio.Project.Settings.Player.Sprite);
        Assert.Equal("night-watch", desk.Studio.Art.Id);
        Assert.Equal("night-watch", name.Text);
        Assert.Contains("night-watch", desk.Studio.Art.SpriteNames);
        desk.Press(Key.Z, RawInputModifiers.Control); // the text box has the focus
        desk.Studio.Undo.Execute();
        desk.Settle();
        Assert.Equal(old, desk.Studio.Project.Settings.Player.Sprite);

        string set = desk.Studio.Project.Tilesets.Keys.First();
        desk.Studio.Art.Open(set, true);
        desk.Settle();
        desk.Studio.Art.Rename("Old Stones");
        desk.Settle();
        Assert.Equal("old-stones", desk.Studio.Art.Id);
        Assert.DoesNotContain(desk.Studio.Project.Rooms.Values, r => r.Tileset == set);
        Assert.DoesNotContain(Validator.Check(desk.Studio.Project), d => d.Severity == Severity.Error);
        Assert.True(await desk.Studio.SaveAsync());
        Assert.True(File.Exists(Path.Combine(desk.Folder, "tiles", "old-stones.json")));
        Assert.False(File.Exists(Path.Combine(desk.Folder, "tiles", set + ".json")));
    }

    [AvaloniaFact]
    public async Task Work_is_saved_by_itself_when_asked_for()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Rooms.RoomName = "Not yet";
        await Task.Delay(2600, TestContext.Current.CancellationToken);
        desk.Settle();
        Assert.True(desk.Studio.Session!.IsChanged); // off unless asked for
        var model = new PreferencesDialog(desk.Studio) { AutoSave = true };
        await desk.WaitAsync(() => !desk.Studio.Session.IsChanged, "what was waiting");
        desk.Rooms.RoomName = "Saved hall";
        await desk.WaitAsync(() => !desk.Studio.Session.IsChanged, "the next change");
        Assert.Contains("Saved hall", File.ReadAllText(Path.Combine(desk.Folder, "rooms", desk.Rooms.RoomId + ".json")), StringComparison.Ordinal);
        desk.Studio.Undo.Execute();
        Assert.Equal("Not yet", desk.Rooms.RoomName);
        Assert.True(await desk.Studio.MayLeaveAsync()); // without a question
        Assert.False(desk.Studio.Session.IsChanged);
        Assert.True(model.AutoSave);
    }

    [AvaloniaFact]
    public async Task The_player_walks_faster_from_the_inspector()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Rooms.Open(desk.Studio.Project.Settings.Player.Room);
        desk.Rooms.Layer = Layer.Objects;
        desk.Rooms.Chosen = ObjectChoice.Player;
        desk.Settle();
        var box = desk.Window.GetVisualDescendants().OfType<ComboBox>().First(c => c.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(c) == "How fast the player walks");
        Assert.Equal(1, box.SelectedIndex);
        box.SelectedIndex = 2;
        desk.Settle();
        Assert.Equal(WalkSpeed.Quick, desk.Studio.Project.Settings.Player.Speed);
        desk.Shot("player-speed");
        desk.Studio.Undo.Execute();
        desk.Settle();
        Assert.Equal(1, box.SelectedIndex);
    }

    [AvaloniaFact]
    public async Task Keys_are_chosen_and_kept()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Studio.PlayButtons.Execute();
        await desk.WaitAsync(() => desk.Window.GetVisualDescendants().OfType<ButtonsView>().Any(v => v.IsEffectivelyVisible), "the dialog");
        var b = desk.Studio.Settings.Buttons;
        Button Key_(string name) => desk.Window.GetVisualDescendants().OfType<Button>().First(x => x.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(x) == $"Key for {name}");
        desk.Click(Key_("Up"));
        Assert.Equal("Press a key", Key_("Up").Content);
        desk.Shot("keys");
        desk.Press(Key.W);
        Assert.Equal(Key.W, b.KeyFor(Keys.Up));
        // Taking another button's key gives it this one's.
        desk.Click(Key_("Button 1"));
        desk.Press(Key.X);
        Assert.Equal((Key.X, Key.Z), (b.KeyFor(Keys.One), b.KeyFor(Keys.Two)));
        desk.Click(Key_("Button 2"));
        desk.Press(Key.F8);
        Assert.Contains("Choose another key", desk.Get<TextBlock>("Note").Text);
        desk.Press(Key.Escape);
        Assert.Equal(Key.Z, b.KeyFor(Keys.Two));
        Assert.True(desk.Get<ButtonsView>().IsVisible); // Esc only stopped the waiting
        var kept = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(System.Text.Json.JsonSerializer.Serialize(desk.Studio.Settings))!;
        Assert.Equal(Key.W, kept.Buttons.KeyFor(Keys.Up));
        desk.Click(desk.Button("Put the usual ones back"));
        Assert.Equal(Key.Up, b.KeyFor(Keys.Up));
        desk.Click(desk.Button("Done"));
        await desk.WaitAsync(() => !desk.Window.GetVisualDescendants().OfType<ButtonsView>().Any(), "the dialog to close");
    }

    [AvaloniaTheory, InlineData(100), InlineData(200)]
    public async Task The_new_settings_fit(int percent)
    {
        await using var desk = await Desk.OpenAsync(s => s.Scale = percent);
        desk.Studio.Preferences.Execute();
        await desk.WaitAsync(() => desk.Window.GetVisualDescendants().OfType<PreferencesView>().Any(), "preferences");
        var button = desk.Button("Keys and controller");
        button.BringIntoView();
        desk.Shot($"preferences-{percent}");
        desk.Click(button);
        await desk.WaitAsync(() => desk.Window.GetVisualDescendants().OfType<ButtonsView>().Any(), "the keys");
        desk.Shot($"keys-{percent}");
        desk.Click(desk.Button("Done"));
        await desk.WaitAsync(() => !desk.Window.GetVisualDescendants().OfType<ButtonsView>().Any(), "the dialog to close");
    }

    [Fact]
    public void A_controllers_buttons_are_given_away()
    {
        string[] names = ["south", "west", "east", "north", "start", "back"];
        Keys Usual(string n) => n switch { "south" or "west" => Keys.One, "east" or "north" => Keys.Two, "start" => Keys.Start, _ => Keys.None };
        var b = new Buttons();
        Keys Held(params string[] down) => b.Held(down, Usual, names);
        Assert.Equal(Keys.One | Keys.Two, Held("west", "east"));
        b.Choose(Keys.One, "east");
        Assert.Equal((Keys.One, Keys.None, Keys.Two), (Held("east"), Held("south"), Held("north")));
        b.Choose(Keys.Start, "back");
        Assert.Equal((Keys.Start, Keys.None), (Held("back"), Held("start")));
        b.Choose(Keys.Two, "east"); // changes hands, so button 1 has its usual ones again
        Assert.Equal((Keys.Two, Keys.One), (Held("east"), Held("south")));
        // Choices made with another kind of controller do not count.
        b.Choose(Keys.One, "#7");
        Assert.Equal(Keys.One, Held("south"));
    }

    // ---- Testing the game

    [AvaloniaFact]
    public async Task The_game_starts_where_the_room_is_clicked()
    {
        await using var desk = await Desk.OpenAsync();
        if (await Ggs.Compiler.Toolchain.LocateAsync() is { Found: null }) Assert.SkipWhen(Environment.GetEnvironmentVariable("GGS_REQUIRE_TOOLS") != "1", "SDCC is not installed.");
        var picker = new Picker(desk.Window);
        desk.Studio.Shell = picker;
        var start = desk.Studio.Project.Settings.Player;
        desk.Press(Key.F6, RawInputModifiers.Shift);
        Assert.True(desk.Rooms.PickingSpot);
        desk.Press(Key.Escape);
        Assert.False(desk.Rooms.PickingSpot);
        desk.Press(Key.F6, RawInputModifiers.Shift);
        desk.Click(desk.Canvas, desk.Canvas.CentreOf(0, 0));
        Assert.Contains(picker.Told, t => t.Contains("does not fit", StringComparison.Ordinal));
        Assert.True(desk.Rooms.PickingSpot);
        desk.Window.MouseMove(desk.At(desk.Canvas, desk.Canvas.CentreOf(11, 11)));
        desk.Shot("play-spot");
        desk.Click(desk.Canvas, desk.Canvas.CentreOf(11, 11));
        Assert.False(desk.Rooms.PickingSpot);
        await desk.WaitAsync(() => desk.Window.PlayWindow is { Frames: > 60 }, "the game", 120);
        var play = desk.Window.PlayWindow!;
        Inside? now = null;
        play.Looked += inside => now = inside;
        await desk.WaitAsync(() => now is not null, "the player");
        Assert.Equal((88, 88), (now!.X, now.Y));
        Assert.Equal(start, desk.Studio.Project.Settings.Player); // the project is as it was

        // Keep a moment, walk away, and go back to it.
        void Tap(Key key) { play.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null); play.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null); }
        Tap(Key.F3);
        Tap(Key.F2);
        play.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.None, null);
        await desk.WaitAsync(() => now.X <= 60, "the player to walk");
        play.KeyRelease(Key.Left, RawInputModifiers.None, PhysicalKey.None, null);
        Shots.Save(play, "play-moment");
        Tap(Key.F3);
        await desk.WaitAsync(() => now.X == 88, "the moment");
        // While frozen as well.
        play.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.None, null);
        await desk.WaitAsync(() => now.Y < 80, "the player to go up");
        play.KeyRelease(Key.Up, RawInputModifiers.None, PhysicalKey.None, null);
        Tap(Key.F8);
        await desk.WaitAsync(() => play.IsFrozen, "the game to freeze");
        Tap(Key.F3);
        await desk.WaitAsync(() => now.Y >= 86, "the moment while frozen");
        Assert.True(play.IsFrozen);
        Tap(Key.F8);

        // Fast is four steps for each picture. Counted from picture to picture, so a slow computer changes nothing.
        Tap(Key.F7);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        desk.Settle();
        var places = new List<int>();
        play.Looked += inside => places.Add(inside.X);
        play.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.None, null);
        await desk.WaitAsync(() => now.X > 120, "the player to run");
        var steps = places.Zip(places.Skip(1), (a, b) => b - a).Where(d => d > 0).Order().ToList();
        Assert.True(steps[steps.Count / 2] >= 4, $"The steps were {string.Join(", ", steps)}.");
        play.Close();
    }

    [AvaloniaFact]
    public async Task The_play_window_uses_the_chosen_keys()
    {
        await using var desk = await Desk.OpenAsync(s => { s.Buttons.Choose(Keys.Right, Key.D); s.Buttons.Choose(Keys.One, Key.Space); });
        if (await Ggs.Compiler.Toolchain.LocateAsync() is { Found: null }) Assert.SkipWhen(Environment.GetEnvironmentVariable("GGS_REQUIRE_TOOLS") != "1", "SDCC is not installed.");
        desk.Press(Key.F5);
        await desk.WaitAsync(() => desk.Window.PlayWindow is { Frames: > 60 }, "the game", 120);
        var play = desk.Window.PlayWindow!;
        Assert.Contains("Up, Down, Left, D move, Space is 1", play.Hint);
        Inside? now = null;
        play.Looked += inside => now = inside;
        await desk.WaitAsync(() => now is not null, "the player");
        int x = now!.X;
        play.KeyPress(Key.D, RawInputModifiers.None, PhysicalKey.None, null);
        await desk.WaitAsync(() => now.X > x + 8, "the player to walk");
        Shots.Save(play, "play-own-keys");
        play.Close();
    }
}
