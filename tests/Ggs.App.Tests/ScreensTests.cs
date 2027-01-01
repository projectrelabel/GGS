using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.App.Views;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Tests;

/// <summary>Enemies, coins, doors, screens and counts, all made without code.</summary>
public class ScreensTests
{
    internal static void AddReady(Desk desk, string name)
    {
        desk.Rooms.Layer = Layer.Objects;
        desk.Settle();
        var menu = (MenuFlyout)desk.Get<Button>("NewKind").Flyout!;
        var item = menu.Items.OfType<MenuItem>().First(i => Avalonia.Automation.AutomationProperties.GetName(i) == name);
        item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        desk.Settle();
    }

    [AvaloniaFact]
    public async Task Ready_made_things_work_as_soon_as_they_are_placed()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Rooms.Layer = Layer.Objects;
        desk.Settle();
        desk.Click(desk.Get<Button>("NewKind"));
        desk.Shot("ready-menu");
        desk.Press(Key.Escape);
        (string, int, int)[] places = [("Enemy", 14, 3), ("Coin", 8, 5), ("Key", 4, 13), ("Locked door", 12, 10), ("Heart", 15, 13), ("Shooter", 4, 5), ("Pot", 8, 13)];
        foreach (var (name, x, y) in places)
        {
            AddReady(desk, name);
            Assert.Equal(name, desk.Rooms.Adding.Name);
            desk.Drag((x, y), (x, y));
        }
        var p = desk.Studio.Project;
        Assert.Equal(["Enemy", "Coin", "Key", "Locked door", "Heart", "Shooter", "Pot"], desk.Rooms.Room.Objects.Select(o => o.Name));
        Assert.Equal(("health", (byte)3), (p.Health, p.Variables.First(v => v.Name == "health").Start));
        Assert.Equal([new("health", HudIcon.Heart), new("coins", HudIcon.Coin), new("keys", HudIcon.Key)], p.Hud);
        Assert.Empty(Validator.Check(p));
        desk.Rooms.Chosen = new(Thing.Object, 3);
        desk.Shot("ready-room");
        Assert.True(await desk.Studio.SaveAsync());
        Assert.Empty(ProjectStore.Load(desk.Folder).Diagnostics);
        Assert.True((await desk.Studio.BuildAsync())?.Succeeded, string.Join("\n", desk.Studio.Problems));

        // Adding one is a single undo, with everything that came along.
        int undone = 0;
        while (desk.Studio.Session!.CanUndo) { desk.Studio.Session.Undo(); undone++; }
        Assert.Equal(places.Length * 2, undone);
        Assert.Null(desk.Studio.Project.Health);
    }

    [AvaloniaFact]
    public async Task A_guard_is_given_a_path_with_the_mouse_and_the_keys()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Rooms.Layer = Layer.Objects;
        desk.Rooms.AddKind();
        desk.Rooms.KindName = "Guard";
        desk.Rooms.KindMoves = (int)Movement.Path;
        desk.Settle();
        desk.Drag((3, 4), (3, 4));
        Assert.True(desk.Rooms.HasPath);
        Assert.Equal([new(8, 4)], desk.Rooms.Stops); // it starts with somewhere to go
        desk.Drag((9, 5), (13, 5));
        Assert.Equal([new(12, 4)], desk.Rooms.Stops);
        desk.Click(desk.Button("Add a stop"));
        Assert.Equal([new(12, 4), new(12, 9)], desk.Rooms.Stops);
        Assert.Equal(1, desk.Rooms.ChosenStop);
        desk.Canvas.Focus();
        desk.Press(Key.Left);
        desk.Press(Key.Left);
        desk.Press(Key.Up);
        Assert.Equal(new(10, 8), desk.Rooms.Stops[1]);
        desk.Shot("path");
        desk.Press(Key.Delete);
        Assert.Equal([new(12, 4)], desk.Rooms.Stops);
        Assert.Single(desk.Rooms.Room.Objects);
        // The guard itself is still there to be moved, and its stops stay where they are.
        desk.Drag((3, 4), (4, 6));
        Assert.Equal((4, 6), (desk.Rooms.Room.Objects[0].X, desk.Rooms.Room.Objects[0].Y));
        Assert.Equal([new(12, 4)], desk.Rooms.Stops);

        // Pushing and walking do not mix, and one gives way to the other.
        desk.Rooms.KindPushable = true;
        Assert.Equal(0, desk.Rooms.KindMoves);
        desk.Rooms.KindMoves = (int)Movement.Chase;
        Assert.False(desk.Rooms.KindPushable);
        desk.Settle();
        desk.Shot("chase");
    }

    [AvaloniaFact]
    public async Task What_a_touch_does_is_chosen_from_lists()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Rooms.Layer = Layer.Objects;
        desk.Rooms.AddKind();
        ObjectKind Kind() => desk.Studio.Project.Objects["object"];
        desk.Rooms.KindTouch = (int)TouchAction.Collect;
        Assert.Equal((TouchAction.Collect, "coins", false), (Kind().Touch, Kind().Counter, Kind().Solid));
        desk.Rooms.KindCounter = desk.Rooms.CounterNames.ToList().IndexOf("gems (new)");
        Assert.Equal("gems", Kind().Counter);
        Assert.Equal(["coins", "gems"], desk.Studio.Project.Variables.Select(v => v.Name));
        desk.Rooms.KindTouch = (int)TouchAction.Unlock;
        Assert.Equal(("keys", true), (Kind().Counter, Kind().Solid));
        desk.Rooms.KindTouch = (int)TouchAction.Hurt;
        Assert.Equal("health", desk.Studio.Project.Health);
        desk.Settle();
        desk.Shot("touch");
        Assert.Empty(Validator.Check(desk.Studio.Project));

        // The event list can name the kind, and reads it back by its name.
        desk.Studio.Events.Add(null);
        desk.Studio.Events.ChooseWhen(0, EventCatalogue.Find("player-touches-any")!);
        desk.Settle();
        Assert.StartsWith("When the player touches any Crate,", desk.Studio.Events.Reading);
        Assert.Empty(desk.Studio.Events.Problems);
    }

    [AvaloniaFact]
    public async Task An_attack_and_what_it_beats_are_chosen_from_lists()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Rooms.Layer = Layer.Objects;
        AddReady(desk, "Enemy");
        desk.Drag((14, 3), (14, 3));
        AddReady(desk, "Pot");
        desk.Drag((8, 13), (8, 13));
        AddReady(desk, "Shooter");
        desk.Drag((4, 5), (4, 5));
        ObjectKind Kind(string id) => desk.Studio.Project.Objects[id];
        Assert.Equal("coin", Kind("pot").Leaves);
        Assert.Equal(("stone", "crash"), (Kind("shooter").Shot, Kind("shooter").BeatenSound));
        Assert.Null(desk.Studio.Project.Attack);

        // From the inspector of something that can be beaten.
        Assert.True(desk.Rooms.NoAttack);
        desk.Settle();
        var give = desk.Window.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && b.Content is "Give the player a sword");
        give.BringIntoView();
        desk.Settle();
        desk.Shot("fight-none");
        desk.Click(give);
        Assert.Equal((AttackWay.Swing, "sword", "swish"), (desk.Studio.Project.Attack!.Way, desk.Studio.Project.Attack.Sprite, desk.Studio.Project.Attack.Sound));
        Assert.False(desk.Rooms.NoAttack);
        desk.Rooms.Chosen = new(Thing.Object, 1);
        desk.Rooms.KindLeaves = desk.Rooms.LeavesNames.ToList().IndexOf("Enemy");
        Assert.Equal("enemy", Kind("pot").Leaves);
        desk.Rooms.KindStrength = 3;
        desk.Rooms.KindStaysBeaten = true;
        desk.Rooms.KindShot = desk.Rooms.ShotNames.ToList().IndexOf("stone");
        desk.Rooms.KindMoves = (int)Movement.Guard;
        Assert.Equal((3, true, "stone", Movement.Guard), (Kind("pot").Strength, Kind("pot").StaysBeaten, Kind("pot").Shot, Kind("pot").Moves));
        Assert.True(desk.Rooms.HasPath && desk.Rooms.KindSees);
        desk.Window.GetVisualDescendants().OfType<ComboBox>().Single(b => b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(b) == "Sound when it shoots").BringIntoView();
        desk.Settle();
        desk.Shot("fight-kind");
        Assert.Empty(Validator.Check(desk.Studio.Project));

        desk.Press(Key.D5, Avalonia.Input.RawInputModifiers.Control);
        var screens = desk.Studio.Screens;
        screens.Index = 3;
        desk.Settle();
        desk.Shot("attack-swing");
        screens.AttackIndex = 2;
        Assert.Equal((AttackWay.Throw, "stone"), (desk.Studio.Project.Attack!.Way, desk.Studio.Project.Attack.Sprite));
        screens.AttackNeed = screens.AttackNeeds.ToList().IndexOf("coins");
        screens.AttackUsesUp = true;
        screens.AttackStrength = 2;
        screens.AttackButton = 0;
        desk.Settle();
        desk.Shot("attack-throw");
        Assert.Equal(new PlayerAttack(AttackWay.Throw, "stone") { Button = 1, Strength = 2, Sound = "swish", Needs = "coins", UsesUp = true }, desk.Studio.Project.Attack);
        Assert.True(await desk.Studio.SaveAsync());
        Assert.Equal(desk.Studio.Project.Attack, ProjectStore.Load(desk.Studio.Folder!).Project!.Attack);
        screens.AttackIndex = 0;
        Assert.Null(desk.Studio.Project.Attack);

        // What only hurt the player until now can be beaten once there is an attack.
        desk.Studio.Edit("Weaken", p => p with { Objects = p.Objects.SetItem("enemy", p.Objects["enemy"] with { Strength = 0 }) });
        screens.AttackIndex = 1;
        Assert.Equal(1, Kind("enemy").Strength);
    }

    [AvaloniaFact]
    public async Task Screens_are_added_edited_and_seen()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Press(Key.D5, Avalonia.Input.RawInputModifiers.Control);
        Assert.True(desk.Studio.IsScreens);
        desk.Shot("screens-none");
        desk.Click(desk.Get<Button>("AddScreenButton"));
        Assert.Equal("Tide house", desk.Studio.Project.Screens[ScreenKind.Title].Heading);
        var heading = desk.Get<TextBox>("HeadingBox");
        desk.Click(heading);
        heading.SelectAll();
        desk.Type("The ");
        desk.Type("tide");
        Assert.True(heading.IsKeyboardFocusWithin, "typing must not lose the focus");
        Assert.Equal("The tide", desk.Studio.Project.Screens[ScreenKind.Title].Heading);
        desk.Studio.Screens.Words = "A night at the pump house";
        desk.Studio.Screens.RoomIndex = 1;
        Assert.Equal("porch", desk.Studio.Project.Screens[ScreenKind.Title].Room);
        desk.Shot("screens-title");

        // What cannot be shown is explained beside it, and a build leads back here.
        desk.Studio.Screens.Heading = "Extraordinary";
        desk.Settle();
        Assert.Contains("does not fit", desk.Get<TextBlock>("ProblemText").Text);
        desk.Shot("screens-problem");
        desk.Studio.Section = Section.Rooms;
        await desk.Studio.BuildAsync();
        desk.Studio.GoTo(desk.Studio.Problems.First(d => d.Severity == Severity.Error));
        Assert.Equal((true, 0), (desk.Studio.IsScreens, desk.Studio.Screens.Index));
        desk.Studio.Session!.Undo();

        foreach (int i in new[] { 1, 2 })
        {
            desk.Studio.Screens.Index = i;
            desk.Studio.Screens.Add();
            desk.Settle();
            desk.Shot($"screens-{i}");
        }
        var list = desk.Get<ListBox>("ScreenList");
        desk.Click(list.ContainerFromIndex(ScreensEditor.Play)!);
        desk.Studio.Screens.HasHealth = true;
        desk.Studio.Screens.FullHealth = 5;
        desk.Studio.Screens.AddCount();
        desk.Settle();
        Assert.Equal([new("health", HudIcon.Heart), new("coins", HudIcon.Coin)], desk.Studio.Project.Hud);
        Assert.Equal(5, desk.Studio.Project.Variables.First(v => v.Name == "health").Start);
        desk.Shot("screens-play");
        desk.Studio.Target = Target.MasterSystem;
        desk.Shot("screens-play-sms");
        Assert.True((await desk.Studio.BuildAsync())?.Succeeded, string.Join("\n", desk.Studio.Problems));
        desk.Studio.Screens.Remove(); // nothing to remove here
        Assert.Equal(3, desk.Studio.Project.Screens.Count);
    }

    private static Avalonia.Point At(Desk desk, int ornament)
    {
        var preview = desk.Get<ScreenPreview>("ScreenPreview");
        return preview.TranslatePoint(preview.Box(desk.Studio.Screens, ornament).Center, desk.Window)!.Value;
    }

    [AvaloniaFact]
    public async Task A_screen_is_decorated_with_the_mouse()
    {
        await using var desk = await Desk.OpenAsync();
        var screens = desk.Studio.Screens;
        screens.Open(0);
        screens.Add();
        desk.Settle();
        Assert.False(ScreenLook.IsDecorated(screens.Current!));
        desk.Get<ComboBox>("FrameBox").SelectedIndex = (int)FrameKind.Leaves;
        desk.Settle();
        Assert.Equal(FrameKind.Leaves, screens.Look.Frame);
        Assert.Contains("covers part of the frame", desk.Get<TextBlock>("ProblemText").Text); // "Tide house" is one letter too long
        screens.Heading = "Tide hall";
        Assert.Equal("", screens.Problem);

        // The menu shows every picture and every sprite.
        var add = desk.Get<Button>("AddOrnamentButton");
        add.BringIntoView();
        desk.Settle();
        desk.Click(add);
        desk.Shot("deco-menu");
        var menu = (Control)((Flyout)add.Flyout!).Content!;
        var pictures = menu.GetVisualDescendants().OfType<Button>().ToList();
        Assert.Equal(Enum.GetNames<OrnamentPicture>().Concat(desk.Studio.Project.Sprites.Keys), pictures.Select(b => Avalonia.Automation.AutomationProperties.GetName(b)));
        pictures[(int)OrnamentPicture.Skull].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        desk.Settle();
        Assert.False(add.Flyout!.IsOpen);
        screens.AddOrnament(OrnamentPicture.Star, desk.Studio.Project.Sprites.Keys.First());
        screens.AddOrnament(OrnamentPicture.Moon);
        desk.Settle();
        Assert.Equal((3, 2), (screens.Ornaments.Length, screens.Chosen));

        // Dragging moves the one under the mouse in whole tiles, and is one step to undo.
        var preview = desk.Get<ScreenPreview>("ScreenPreview");
        double tile = preview.Box(screens, 0).Width / 2;
        var from = At(desk, 0);
        desk.Window.MouseDown(from, MouseButton.Left);
        for (int i = 1; i <= 8; i++) desk.Window.MouseMove(from + new Avalonia.Point(tile * i / 2, tile * i));
        desk.Window.MouseUp(from + new Avalonia.Point(tile * 4, tile * 8), MouseButton.Left);
        desk.Settle();
        Assert.Equal((0, 5, 9), (screens.Chosen, screens.Ornaments[0].X, screens.Ornaments[0].Y));
        desk.Shot("deco-title");
        desk.Studio.Session!.Undo();
        Assert.Equal((1, 1), (screens.Ornaments[0].X, screens.Ornaments[0].Y));
        desk.Studio.Session.Redo();
        desk.Press(Key.Right);
        desk.Press(Key.Up);
        Assert.Equal((6, 8), (screens.Ornaments[0].X, screens.Ornaments[0].Y));
        desk.Get<CheckBox>("FlipBox").IsChecked = true;
        Assert.True(screens.Ornaments[0].Flip);
        desk.Press(Key.Delete);
        Assert.Equal((2, false), (screens.Ornaments.Length, screens.HasChosen));

        // On the Master System's larger picture they are dragged just the same.
        desk.Studio.Target = Target.MasterSystem;
        desk.Settle();
        tile = preview.Box(screens, 0).Width / 2;
        from = At(desk, 1);
        desk.Window.MouseDown(from, MouseButton.Left);
        desk.Window.MouseMove(from + new Avalonia.Point(tile * 8, tile * -8));
        desk.Window.MouseUp(from + new Avalonia.Point(tile * 8, tile * -8), MouseButton.Left);
        var seen = Ornament.On(Target.MasterSystem, screens.Ornaments[1].X, screens.Ornaments[1].Y);
        Assert.Equal(1, screens.Chosen);
        desk.Shot("deco-title-sms");
        Assert.Equal((9, 13), seen);
        desk.Studio.Target = Target.GameGear;

        // Colours come from the palette of what is behind.
        screens.SetPaper(5);
        screens.SetLine(3);
        desk.Settle();
        Assert.Equal((5, 3), (screens.Colours!.Value.Paper, screens.Colours!.Value.Line));
        screens.RoomIndex = 1;
        screens.HasBox = false;
        desk.Settle();
        desk.Shot("deco-room");
        Assert.Contains("background tiles", screens.TilesNote);

        // One button gives the others the same look.
        screens.Open(2);
        screens.Add();
        screens.Open(0);
        screens.CopyLook();
        Assert.Equal(screens.Look, desk.Studio.Project.Screens[ScreenKind.Ending].Look);
        Assert.Empty(Validator.Check(desk.Studio.Project));
        Assert.True(await desk.Studio.SaveAsync());
        Assert.True((await desk.Studio.BuildAsync())?.Succeeded, string.Join("\n", desk.Studio.Problems));
    }

    [AvaloniaFact]
    public async Task Chapter_screens_are_made_without_code()
    {
        await using var desk = await Desk.OpenAsync();
        var screens = desk.Studio.Screens;
        screens.Open(ScreensEditor.Play);
        desk.Settle();
        void New(string kind)
        {
            var item = ((MenuFlyout)desk.Get<Button>("NewCard").Flyout!).Items.OfType<MenuItem>().First(i => Avalonia.Automation.AutomationProperties.GetName(i) == kind);
            item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            desk.Settle();
        }
        desk.Click(desk.Get<Button>("NewCard"));
        desk.Shot("card-new");
        desk.Press(Key.Escape);
        New("Story page");
        Assert.Equal(("Chapter 1", ScreensEditor.Play + 1, true), (screens.Title, screens.Index, screens.IsNotShown));
        screens.Heading = "";
        screens.Words = "The tide took the bridge in the night. Nobody has come up from the pump house since.";
        desk.Settle();
        desk.Shot("card-story");

        // Something has to show it, and one button makes that. It is only shown once.
        desk.Get<Button>("ShowItButton").BringIntoView();
        desk.Settle();
        desk.Click(desk.Get<Button>("ShowItButton"));
        Assert.True(desk.Studio.IsEvents);
        Assert.Equal("When the room starts, if seen-chapter-1 is equal to 0, set seen-chapter-1 to 1, then show the screen Chapter 1.", desk.Studio.Events.Reading);
        desk.Shot("card-event");
        screens.Open(ScreensEditor.Play + 1);
        desk.Settle();
        Assert.False(screens.IsNotShown);

        New("List of chapters");
        Assert.Equal("Chapters", screens.Title);
        Assert.Equal(["Chapter 1", "Quit"], screens.Entries.Select(e => e.Text));
        screens.AddEntry();
        Assert.Equal(["Chapter 1", "Chapter 2", "Quit"], screens.Entries.Select(e => e.Text)); // the way out stays last
        screens.SetGoes(1, 3);
        Assert.Equal((EntryGoes.Room, "pump-hall"), (screens.Entries[1].Goes, screens.Entries[1].Room));
        screens.SetDone(0, screens.DoneNames.Count - 1);
        Assert.Equal("chapter-1-done", screens.Entries[0].Done);
        screens.SetNeeds(1, screens.NeedsNames.ToList().IndexOf("chapter-1-done"));
        Assert.Equal("chapter-1-done", screens.Entries[1].Needs);
        desk.Settle();
        desk.Shot("card-list");
        desk.Get<Button>("AddEntryButton").BringIntoView();
        desk.Settle();
        desk.Shot("card-list-entries");
        Assert.Empty(Validator.Check(desk.Studio.Project));

        // Names stay apart, and typing one does not lose the place.
        var name = desk.Get<TextBox>("CardNameBox");
        name.BringIntoView();
        desk.Settle();
        desk.Click(name);
        name.SelectAll();
        desk.Type("Chapter 1");
        desk.Press(Key.Enter);
        Assert.Equal("Chapter 1 2", screens.Title);
        Assert.Equal(["Chapter 1", "Chapter 1 2"], desk.Studio.Project.Cards.Values.Select(c => c.Title));

        // A problem leads back to its screen.
        screens.SetNeeds(0, 1);
        screens.SetNeeds(2, 1);
        desk.Settle();
        Assert.Contains("every entry can be locked", desk.Get<TextBlock>("ProblemText").Text);
        desk.Studio.Section = Section.Rooms;
        screens.Index = 0;
        desk.Studio.GoTo(Validator.Check(desk.Studio.Project).First(d => d.Severity == Severity.Error));
        Assert.Equal((true, "Chapter 1 2"), (desk.Studio.IsScreens, screens.Title));
        desk.Studio.Session!.Undo();
        desk.Studio.Session.Undo();
        Assert.True((await desk.Studio.BuildAsync())?.Succeeded, string.Join("\n", desk.Studio.Problems));
        screens.Remove();
        Assert.Equal((1, 0), (desk.Studio.Project.Cards.Count, screens.Index));
    }

    [AvaloniaFact]
    public async Task A_project_from_the_version_before_opens_and_the_original_is_kept()
    {
        string folder = Path.Combine(Path.GetTempPath(), "ggs-old-" + Guid.NewGuid().ToString("n"));
        foreach (string file in Directory.EnumerateFiles(Studio.ExampleFolder(Studio.Annex), "*", SearchOption.AllDirectories))
        {
            string to = Path.Combine(folder, Path.GetRelativePath(Studio.ExampleFolder(Studio.Annex), file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            if (file.EndsWith(".json")) File.WriteAllText(to, File.ReadAllText(file).Replace("\"format\": 2", "\"format\": 1"));
            else File.Copy(file, to);
        }
        try
        {
            string old = File.ReadAllText(Path.Combine(folder, "project.json"));
            Assert.Contains("\"format\": 1", old);
            await using var desk = await Desk.OpenAsync(project: false);
            Assert.Null(await desk.Studio.OpenAsync(folder));
            desk.Settle();
            Assert.Equal(5, desk.Studio.Project.Rooms.Count);
            Assert.Empty(desk.Studio.Problems);
            Assert.Contains("\"format\": 2", File.ReadAllText(Path.Combine(folder, "project.json")));
            Assert.Contains(Directory.EnumerateFiles(folder, "project.json", SearchOption.AllDirectories), f => File.ReadAllText(f) == old);
        }
        finally { Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task Playing_from_a_room_skips_the_title()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Studio.Screens.Open(0);
        desk.Studio.Screens.Add();
        await desk.Studio.PlayAsync("pump-hall");
        Assert.NotNull(desk.Window.PlayWindow);
        string Built() => File.ReadAllText(Directory.EnumerateFiles(Path.Combine(desk.Folder, ProjectStore.WorkFolder), "ggs_data.h", SearchOption.AllDirectories).MaxBy(File.GetLastWriteTimeUtc)!);
        Assert.Contains("#define ggs_screen_count 0", Built());
        await desk.Studio.BuildAsync();
        Assert.Contains("#define ggs_screen_count 1", Built());
        Assert.True(desk.Studio.Project.Screens.ContainsKey(ScreenKind.Title)); // only that run goes without
    }

    [AvaloniaFact]
    public async Task News_is_told_once_after_an_update_and_never_to_a_new_user()
    {
        Assert.Equal(Updates.Version, News.All[0].Version);
        Assert.Equal(["0.16.0", "0.15.0", "0.14.0", "0.13.0", "0.12.0", "0.11.0", "0.10.1", "0.10.0", "0.9.2", "0.9.1", "0.9.0", "0.8.0", "0.7.0", "0.6.0", "0.5.0", "0.4.0", "0.3.1", "0.3.0"], News.Since("0.2.0").Select(n => n.Version));
        Assert.Equal(["0.16.0", "0.15.0", "0.14.0", "0.13.0", "0.12.0", "0.11.0", "0.10.1", "0.10.0", "0.9.2", "0.9.1", "0.9.0", "0.8.0", "0.7.0", "0.6.0", "0.5.0", "0.4.0", "0.3.1", "0.3.0"], News.Since(null).Select(n => n.Version)); // 0.2.0 and older did not say
        Assert.Equal(["0.16.0", "0.15.0", "0.14.0", "0.13.0", "0.12.0", "0.11.0", "0.10.1", "0.10.0", "0.9.2", "0.9.1", "0.9.0", "0.8.0", "0.7.0", "0.6.0", "0.5.0", "0.4.0", "0.3.1", "0.3.0", "0.2.0"], News.Since("0.1.0").Select(n => n.Version));
        Assert.Equal(["0.16.0", "0.15.0", "0.14.0", "0.13.0", "0.12.0", "0.11.0", "0.10.1", "0.10.0", "0.9.2", "0.9.1", "0.9.0", "0.8.0", "0.7.0", "0.6.0", "0.5.0", "0.4.0", "0.3.1"], News.Since("0.3.0").Select(n => n.Version));
        Assert.Equal(["0.16.0", "0.15.0", "0.14.0", "0.13.0", "0.12.0", "0.11.0", "0.10.1", "0.10.0", "0.9.2", "0.9.1", "0.9.0", "0.8.0", "0.7.0", "0.6.0"], News.Since("0.5.0").Select(n => n.Version));
        Assert.Equal(["0.16.0", "0.15.0", "0.14.0", "0.13.0", "0.12.0", "0.11.0", "0.10.1", "0.10.0", "0.9.2", "0.9.1", "0.9.0", "0.8.0", "0.7.0"], News.Since("0.6.0").Select(n => n.Version));
        Assert.Equal(["0.16.0", "0.15.0", "0.14.0", "0.13.0", "0.12.0", "0.11.0", "0.10.1", "0.10.0", "0.9.2", "0.9.1", "0.9.0", "0.8.0"], News.Since("0.7.0").Select(n => n.Version));
        Assert.Equal(["0.16.0", "0.15.0", "0.14.0", "0.13.0", "0.12.0", "0.11.0", "0.10.1", "0.10.0", "0.9.2", "0.9.1", "0.9.0"], News.Since("0.8.0").Select(n => n.Version));
        Assert.Equal(["0.16.0", "0.15.0", "0.14.0", "0.13.0", "0.12.0", "0.11.0", "0.10.1", "0.10.0", "0.9.2", "0.9.1"], News.Since("0.9.0").Select(n => n.Version));
        Assert.Equal(["0.16.0", "0.15.0", "0.14.0", "0.13.0", "0.12.0", "0.11.0", "0.10.1", "0.10.0", "0.9.2"], News.Since("0.9.1").Select(n => n.Version));
        Assert.Equal(["0.16.0", "0.15.0", "0.14.0", "0.13.0", "0.12.0"], News.Since("0.11.0").Select(n => n.Version));
        Assert.Equal(["0.16.0", "0.15.0", "0.14.0", "0.13.0"], News.Since("0.12.0").Select(n => n.Version));
        Assert.Equal(["0.16.0", "0.15.0", "0.14.0"], News.Since("0.13.0").Select(n => n.Version));
        Assert.Equal(["0.16.0", "0.15.0"], News.Since("0.14.0").Select(n => n.Version));
        Assert.Equal(["0.16.0"], News.Since("0.15.0").Select(n => n.Version));
        Assert.Empty(News.Since("0.16.0"));

        await using var desk = await Desk.OpenAsync(project: false);
        var shown = desk.Studio.ShowNewsAsync();
        desk.Settle();
        Assert.Equal("What's new in GGS", ((NewsDialog)desk.Get<NewsView>().DataContext!).Title);
        desk.Shot("news");
        desk.Press(Key.Enter);
        await shown;
        Assert.Equal(Updates.Version, desk.Studio.Settings.LastVersion);
        await desk.Studio.ShowNewsAsync(); // not again

        await using var fresh = new Fresh();
        await fresh.Studio.ShowNewsAsync();
        Assert.Equal(Updates.Version, fresh.Studio.Settings.LastVersion);
    }

    /// <summary>A studio on a computer that never had GGS. Its shell would fail if anything were shown.</summary>
    private sealed class Fresh : IAsyncDisposable
    {
        public Studio Studio { get; } = new(new AppSettings { IsFirstRun = true }, () => null);
        public ValueTask DisposeAsync() { Studio.Dispose(); return ValueTask.CompletedTask; }
    }

    [AvaloniaTheory]
    [InlineData("light", 150)]
    [InlineData("glass", 100)]
    public async Task Decorations_fit_every_look(string look, int scale)
    {
        await using var desk = await Desk.OpenAsync(settings: s => { s.Scale = scale; s.Theme = look == "light" ? Services.LookChoice.Light : Services.LookChoice.Glass; });
        var screens = desk.Studio.Screens;
        screens.Open(ScreensEditor.Play);
        screens.AddList();
        desk.Settle();
        desk.Shot($"card-list-{look}");
        desk.Get<Button>("AddOrnamentButton").BringIntoView();
        desk.Settle();
        desk.Shot($"deco-{look}");
        desk.Click(desk.Get<Button>("AddOrnamentButton"));
        desk.Shot($"deco-menu-{look}");
        // The title of the panel in use can still be read.
        var titles = desk.Window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text == "Inspector" && t.IsEffectivelyVisible).ToList();
        Assert.NotEmpty(titles);
        var icons = titles.SelectMany(t => t.GetVisualAncestors().OfType<Dock.Avalonia.Controls.ToolChromeControl>().First().GetVisualDescendants().OfType<Button>().Where(b => b.TemplatedParent is Dock.Avalonia.Controls.ToolChromeControl).SelectMany(b => b.GetVisualDescendants())).OfType<Avalonia.Controls.Shapes.Path>().ToList();
        Assert.NotEmpty(icons);
        desk.Window.TryFindResource("MutedColor", desk.Window.ActualThemeVariant, out var muted);
        Assert.All(icons, i => Assert.Equal((Avalonia.Media.Color)muted!, ((Avalonia.Media.ISolidColorBrush)i.Fill!).Color));
        desk.Window.TryFindResource("TextColor", desk.Window.ActualThemeVariant, out var ink);
        Assert.All(titles, t => Assert.Equal((Avalonia.Media.Color)ink!, ((Avalonia.Media.ISolidColorBrush)t.Foreground!).Color));
    }
}
