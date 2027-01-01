using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.App.Views;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Tests;

/// <summary>Drives the real window with mouse and keys, the way a person would.</summary>
internal sealed class Desk : IAsyncDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ggs-ui-" + Guid.NewGuid().ToString("n"));
    public MainWindow Window { get; private init; } = null!;
    public Studio Studio => Window.Studio;
    public RoomEditor Rooms => Studio.Rooms;
    public string Folder => Studio.Folder!;
    public RoomCanvas Canvas => Get<RoomCanvas>();
    /// <summary>The loudest sample of every piece of sound sent out.</summary>
    public System.Collections.Concurrent.ConcurrentQueue<int> Heard { get; private init; } = [];

    public static async Task<Desk> OpenAsync(Action<AppSettings>? settings = null, bool project = true, IUpdates? updates = null, Func<IPads?>? pads = null)
    {
        var s = new AppSettings();
        settings?.Invoke(s);
        var heard = new System.Collections.Concurrent.ConcurrentQueue<int>();
        var desk = new Desk { Heard = heard, Window = new MainWindow(new Studio(s, () => new Ear(heard), updates, pads ?? (() => null))) };
        desk.Window.Show();
        if (project) Assert.Null(await desk.Studio.CreateAsync("Tide house", desk._folder, [Target.GameGear, Target.MasterSystem]));
        desk.Settle();
        return desk;
    }

    public void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    public async Task WaitAsync(Func<bool> done, string what, int seconds = 15)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < until, $"Waited too long for {what}. Status: {Studio.Status}. {string.Join("; ", Studio.Problems)}");
            await Task.Delay(20);
            Settle();
        }
    }

    public T Get<T>(string? name = null) where T : Control => Window.GetVisualDescendants().OfType<T>().First(c => (name is null || c.Name == name) && c.IsEffectivelyVisible);
    public Button Button(string text) => Window.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && (b.Content as string == text || (b.Content as TextBlock)?.Text == text));

    public Point At(Control control, Point? inside = null) => control.TranslatePoint(inside ?? new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)!.Value;
    public void Click(Control control, Point? inside = null)
    {
        if (control is Button) { control.BringIntoView(); Settle(); } // panels scroll
        var p = At(control, inside);
        Window.MouseMove(p);
        Window.MouseDown(p, MouseButton.Left);
        Window.MouseUp(p, MouseButton.Left);
        Settle();
    }
    public void Drag(params (int X, int Y)[] cells)
    {
        var points = cells.Select(c => At(Canvas, Canvas.CentreOf(c.X, c.Y))).ToList();
        Window.MouseMove(points[0]);
        Window.MouseDown(points[0], MouseButton.Left);
        foreach (var p in points.Skip(1)) Window.MouseMove(p);
        Window.MouseUp(points[^1], MouseButton.Left);
        Settle();
    }
    public void Press(Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.KeyPress(key, modifiers, PhysicalKey.None, null);
        Window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        Settle();
    }
    public void Type(string text) { Window.KeyTextInput(text); Settle(); }
    public void Shot(string name) { Settle(); Shots.Save(Window, name); }

    public async ValueTask DisposeAsync()
    {
        if (Studio.Session is { } s) s.MarkSaved(s.Project);
        Window.Close();
        Settle();
        await Task.Delay(50);
        try { Directory.Delete(_folder, true); } catch (IOException) { }
    }
}

/// <summary>Sound output that remembers what it was given and takes no time to play it.</summary>
internal sealed class Ear(System.Collections.Concurrent.ConcurrentQueue<int> heard) : ISoundStream
{
    private int _waiting;
    public int Waiting => _waiting == 0 ? 0 : _waiting--;
    public void Add(ReadOnlySpan<short> samples, int channels)
    {
        int loudest = 0;
        foreach (short s in samples) loudest = Math.Max(loudest, Math.Abs((int)s));
        heard.Enqueue(loudest);
        _waiting++;
    }
    public void Clear() => _waiting = 0;
    public void Dispose() { }
}

/// <summary>The real window, except that it knows which file or folder would be picked.</summary>
internal sealed class Picker(IShell real) : IShell
{
    public (string, byte[])? File { get; init; }
    public string? Folder { get; init; }
    public Answer? Answer { get; init; }
    public List<string> Told { get; } = [];
    public Task<string?> PickFolderAsync(string title) => Task.FromResult(Folder);
    public Task<(string Name, byte[] Bytes)?> PickPictureAsync(string title) => Task.FromResult(File);
    public Task<(string Name, byte[] Bytes)?> PickFileAsync(string title, string kind, IReadOnlyList<string> patterns) => Task.FromResult(File);
    public Task<byte[]?> ReadClipboardPictureAsync() => real.ReadClipboardPictureAsync();
    public Task CopyWordsAsync(string words) => real.CopyWordsAsync(words);
    public Task<Answer> AskAsync(string title, string message, string yes, string? no = null, bool danger = false) => Answer is { } a ? Task.FromResult(a) : real.AskAsync(title, message, yes, no, danger);
    public Task ShowDialogAsync(object model) => real.ShowDialogAsync(model);
    public void Notify(string message, bool isError = false, Offer? offer = null) { Told.Add(message); real.Notify(message, isError, offer); }
    public void ShowGuide() => real.ShowGuide();
    public void ShowPortWindow() => real.ShowPortWindow();
    public void Close() { }
    public void ShowPlayWindow(IReadOnlyList<PlaySession> sessions) => real.ShowPlayWindow(sessions);
}

public class StudioTests
{
    [AvaloniaFact]
    public async Task A_new_project_opens_ready_to_edit()
    {
        await using var desk = await Desk.OpenAsync();
        Assert.Equal("Tide house", desk.Studio.ProjectName);
        Assert.True(File.Exists(Path.Combine(desk.Folder, "project.json")));
        Assert.Equal(2, desk.Window.GetVisualDescendants().OfType<RoomCard>().Count(c => c.IsEffectivelyVisible));
        desk.Shot("editor-dark");
    }

    [AvaloniaFact]
    public async Task The_welcome_screen_offers_a_new_project()
    {
        await using var desk = await Desk.OpenAsync(project: false);
        desk.Shot("welcome");
        desk.Press(Key.F1);
        var guide = desk.Window.OwnedWindows.OfType<GuideWindow>().Single();
        Shots.Save(guide, "guide");
        Assert.True(guide.GetVisualDescendants().OfType<SelectableTextBlock>().Count() > 40);
        guide.Close();
        desk.Click(desk.Button("New project"));
        await desk.WaitAsync(() => desk.Window.GetVisualDescendants().OfType<NewProjectView>().Any(), "the dialog");
        desk.Shot("new-project");
    }

    [AvaloniaFact]
    public async Task A_stroke_paints_without_gaps_and_is_one_undo()
    {
        await using var desk = await Desk.OpenAsync();
        var before = desk.Studio.Project;
        desk.Click(desk.Get<TilePicker>(), desk.Get<TilePicker>().CentreOf(3));
        desk.Drag((3, 3), (12, 8));
        Assert.All(RoomEdit.Line(3, 3, 12, 8), c => Assert.Equal(3, desk.Rooms.Room[c.X, c.Y].Index));
        desk.Press(Key.Z, RawInputModifiers.Control);
        Assert.Same(before, desk.Studio.Project);
        desk.Press(Key.Y, RawInputModifiers.Control);
        Assert.Equal(3, desk.Rooms.Room[3, 3].Index);
    }

    [AvaloniaFact]
    public async Task Every_tool_works_from_the_keyboard()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Canvas.Focus();
        desk.Press(Key.OemCloseBrackets);
        int brush = desk.Rooms.Brush.Index;
        desk.Press(Key.R);
        desk.Press(Key.Down); desk.Press(Key.Right);        // column 3, row 3
        desk.Press(Key.Enter);
        for (int i = 0; i < 3; i++) desk.Press(Key.Right);
        desk.Press(Key.Enter);
        for (int x = 2; x <= 5; x++) Assert.Equal(brush, desk.Rooms.Room[x, 2].Index);
        desk.Press(Key.E);
        desk.Press(Key.Enter);
        Assert.Equal(0, desk.Rooms.Room[5, 2].Index);
        desk.Shot("keyboard");
    }

    [AvaloniaFact]
    public async Task Select_copy_paste_makes_a_stamp()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Click(desk.Window.GetVisualDescendants().OfType<RadioButton>().First(r => r.Content as string == "Select"));
        desk.Drag((0, 0), (2, 1));
        Assert.Equal(new Area(0, 0, 3, 2), desk.Rooms.Selection);
        var corner = desk.Rooms.Room[0, 0];
        desk.Press(Key.C, RawInputModifiers.Control);
        desk.Press(Key.V, RawInputModifiers.Control);
        await desk.WaitAsync(() => desk.Rooms.Stamp is not null, "the stamp");
        desk.Drag((6, 6));
        Assert.Equal(corner, desk.Rooms.Room[6, 6]);
    }

    [AvaloniaTheory, InlineData(LookChoice.Dark), InlineData(LookChoice.Glass)]
    public async Task Painting_does_not_get_much_slower(LookChoice theme)
    {
        await using var desk = await Desk.OpenAsync(s => s.Theme = theme);
        desk.Studio.Edit("largest room", p => p.EditRoom("porch", r => RoomEdit.Resize(r, 32, 28)));
        desk.Settle();
        double Median(Action<int> step)
        {
            var times = new List<double>();
            for (int i = 0; i < 80; i++)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                step(i);
                Dispatcher.UIThread.RunJobs();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                times.Add(clock.Elapsed.TotalMilliseconds);
            }
            times.Sort();
            return times[40];
        }
        // For every frame the test display copies the whole window without a graphics card. A profile showed
        // that to be most of the time, so redrawing one small room card is measured first and taken off.
        var card = desk.Get<RoomPicture>();
        Median(_ => desk.Canvas.InvalidateVisual());
        double display = Median(_ => card.InvalidateVisual());
        var before = desk.Rooms.Room;
        desk.Studio.Session!.BeginGroup("Paint"); // as a stroke of the mouse does
        double step = Median(i => { desk.Rooms.Brush = new(3 + i % 2); desk.Rooms.Apply(Tool.Paint, [(1 + i % 30, 1 + i / 30)], 0, 0); });
        desk.Studio.Session!.EndGroup();
        Assert.NotEqual(before.Tiles, desk.Rooms.Room.Tiles);
        TestContext.Current.SendDiagnosticMessage($"paint: {theme}, a brush step takes {step:0.0} ms, of which about {display:0.0} is the test display");
        // Measured at 14 ms when written. This catches a big slowdown; it does not show 60 frames a second on a real screen.
        Assert.True(step - display < 45, $"A brush step takes {step - display:0.0} ms on top of the test display.");
    }

    [AvaloniaFact]
    public async Task Collision_and_objects_edit_the_room()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Rooms.Layer = Layer.Collision;
        desk.Drag((6, 6), (8, 6));
        Assert.True(desk.Rooms.Room.IsSolid(7, 6, desk.Rooms.Tileset));
        desk.Shot("collision");
        desk.Rooms.Layer = Layer.Objects;
        var start = desk.Studio.Project.Settings.Player;
        desk.Drag((start.X, start.Y), (start.X + 3, start.Y + 2));
        Assert.Equal((start.X + 3, start.Y + 2), (desk.Studio.Project.Settings.Player.X, desk.Studio.Project.Settings.Player.Y));
        int exits = desk.Rooms.Room.Exits.Length;
        desk.Drag((4, 0), (6, 0));
        Assert.Equal(exits + 1, desk.Rooms.Room.Exits.Length);
        Assert.Equal("pump-hall", desk.Rooms.Exit!.To);
        Assert.False(desk.Rooms.Room.IsSolid(5, 0, desk.Rooms.Tileset)); // the wall opened for it
        desk.Shot("objects");
        desk.Press(Key.Delete);
        Assert.Equal(exits, desk.Rooms.Room.Exits.Length);
    }

    [AvaloniaFact]
    public async Task A_reference_shows_its_note_once_and_can_be_hidden()
    {
        await using var desk = await Desk.OpenAsync();
        var adding = desk.Rooms.SetReferenceAsync("Floor plan.png", Sketch());
        await desk.WaitAsync(() => desk.Window.GetVisualDescendants().OfType<QuestionView>().Any(), "the note");
        desk.Shot("reference-note");
        desk.Click(desk.Button("Use this image"));
        await desk.WaitAsync(() => adding.IsCompleted, "the import");
        Assert.True(desk.Studio.Settings.ReferenceNoteSeen);
        Assert.Equal("floor-plan.png", desk.Rooms.Reference!.Image);
        desk.Shot("reference");
        var before = desk.Rooms.Reference;
        desk.Drag((4, 4), (6, 5));
        Assert.Equal((before.X + 16, before.Y + 8), (desk.Rooms.Reference!.X, desk.Rooms.Reference.Y));
        desk.Click(desk.Window.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().First(t => t.Content as string == "Hide reference"));
        Assert.False(desk.Rooms.ReferenceVisible);
        await desk.Rooms.SetReferenceAsync("again.png", Sketch()); // no second note
        Assert.Single(desk.Studio.Project.References);
    }

    private static byte[] Sketch()
    {
        const int size = 640;
        var pixels = new byte[size * size * 4];
        for (int i = 0; i < size; i++)
            for (int w = 0; w < 6; w++)
                foreach (int at in new[] { (40 + w) * size + i, i * size + 40 + w, (590 + w) * size + i, i * size + 590 + w, i * size + 300 + w })
                    pixels.AsSpan(at * 4, 4).Fill(0xE8);
        return PngImage.EncodeRgba(size, size, pixels);
    }

}

/// <summary>Kept apart from StudioTests so that two processes can share the work.</summary>
public class ProjectTests
{
    [AvaloniaFact]
    public async Task Search_finds_rooms_and_actions()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Press(Key.K, RawInputModifiers.Control);
        await desk.WaitAsync(() => desk.Window.GetVisualDescendants().OfType<SearchView>().Any(), "search");
        desk.Settle();
        desk.Type("pump");
        desk.Shot("search");
        desk.Press(Key.Enter);
        await desk.WaitAsync(() => desk.Rooms.RoomId == "pump-hall", "the room to open", 5);
    }

    [AvaloniaFact]
    public async Task Rooms_can_be_added_and_connected_on_the_map()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Click(desk.Button("Add a room"));
        string added = desk.Rooms.RoomId;
        Assert.Equal(3, desk.Studio.Project.Rooms.Count);
        desk.Press(Key.M, RawInputModifiers.Control);
        var map = desk.Get<RoomMap>();
        var cards = map.GetVisualDescendants().OfType<RoomCard>().ToDictionary(c => c.RoomId);
        var (from, to) = (cards["pump-hall"], cards[added]);
        var handle = desk.At(from, new(RoomCard.CardWidth, RoomCard.CardHeight / 2));
        desk.Window.MouseMove(handle);
        desk.Window.MouseDown(handle, MouseButton.Left);
        desk.Window.MouseMove(desk.At(to));
        desk.Window.MouseUp(desk.At(to), MouseButton.Left);
        desk.Settle();
        Assert.Contains(desk.Studio.Project.Rooms["pump-hall"].Exits, e => e.To == added);
        Assert.Empty(Validator.Check(desk.Studio.Project));
        desk.Shot("map");
        var start = desk.At(to);
        desk.Window.MouseDown(start, MouseButton.Left);
        desk.Window.MouseMove(start + new Vector(60, 80));
        desk.Window.MouseMove(start + new Vector(230, 158));
        desk.Window.MouseUp(start + new Vector(230, 158), MouseButton.Left);
        desk.Settle();
        Assert.NotNull(desk.Studio.Project.Rooms[added].Position);
        Assert.True(desk.Rooms.ShowMap); // a drag is not a click
        desk.Shot("map-moved");
    }

    [AvaloniaFact]
    public async Task Unsaved_work_comes_back_after_a_crash()
    {
        await using var desk = await Desk.OpenAsync();
        string folder = desk.Folder;
        desk.Drag((4, 4), (9, 4));
        var painted = desk.Rooms.Room.Tiles;
        await desk.WaitAsync(() => File.Exists(Path.Combine(folder, ".ggs", "recovery", "complete")), "the recovery copy", 15);

        var second = new MainWindow(new Studio(new AppSettings())); // as if GGS had been closed by force and started again
        second.Show();
        var opening = second.Studio.OpenAsync(folder);
        for (int i = 0; i < 200 && !second.GetVisualDescendants().OfType<QuestionView>().Any(); i++) { await Task.Delay(20); desk.Settle(); }
        Shots.Save(second, "recovery");
        ((QuestionDialog)second.GetVisualDescendants().OfType<QuestionView>().First().DataContext!).AcceptCommand.Execute(null);
        await opening;
        Assert.Equal(painted, second.Studio.Project.Rooms["porch"].Tiles);
        Assert.True(second.Studio.Session!.IsChanged);
        Assert.True(await second.Studio.SaveAsync());
        Assert.False(Directory.Exists(Path.Combine(folder, ".ggs", "recovery")));
        second.Close();
    }

    [AvaloniaFact]
    public async Task Preferences_change_the_whole_window()
    {
        await using var desk = await Desk.OpenAsync(s => (s.Theme, s.Scale) = (LookChoice.Light, 100));
        desk.Shot("editor-light");
        desk.Studio.Preferences.Execute();
        await desk.WaitAsync(() => desk.Window.GetVisualDescendants().OfType<PreferencesView>().Any(), "preferences");
        desk.Shot("preferences");
        var model = (PreferencesDialog)desk.Window.GetVisualDescendants().OfType<PreferencesView>().First().DataContext!;
        (model.ScaleIndex, model.Comfortable, model.ThemeIndex) = (2, true, 0);
        model.Close();
        desk.Shot("editor-150-comfortable");
        (model.ScaleIndex, model.Comfortable) = (0, false);
    }

    [AvaloniaFact]
    public async Task Panel_arrangement_is_kept()
    {
        await using var desk = await Desk.OpenAsync();
        var bench = new Workbench(desk.Studio, new Dock.Avalonia.Controls.DockControl());
        string? saved = bench.Save();
        Assert.NotNull(saved);
        desk.Studio.Settings.Layout = saved;
        Assert.Equal(saved, new Workbench(desk.Studio, new Dock.Avalonia.Controls.DockControl()).Save());
        desk.Studio.Settings.Layout = "{ broken";
        Assert.Contains("\"inspector\"", new Workbench(desk.Studio, new Dock.Avalonia.Controls.DockControl()).Save()!, StringComparison.OrdinalIgnoreCase);
        desk.Studio.Settings.Layout = null;
    }

    [AvaloniaFact]
    public async Task Play_runs_the_painted_room_and_takes_keys()
    {
        await using var desk = await Desk.OpenAsync();
        if (await Ggs.Compiler.Toolchain.LocateAsync() is { Found: null })
        {
            Assert.SkipWhen(Environment.GetEnvironmentVariable("GGS_REQUIRE_TOOLS") != "1", "SDCC is not installed.");
            Assert.Fail("SDCC is required here.");
        }
        desk.Press(Key.F5);
        await desk.WaitAsync(() => desk.Window.PlayWindow is { Frames: > 40 }, "the game to run", 120);
        Assert.True(desk.Studio.BuildWorked);
        var play = desk.Window.PlayWindow!;
        Shots.Save(play, "play");
        var before = play.CaptureRenderedFrame();
        play.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.None, null);
        int then = play.Frames;
        await desk.WaitAsync(() => play.Frames > then + 30, "more frames");
        play.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.None, null);
        Shots.Save(play, "play-moved");
        Assert.NotEqual(Bytes(before!), Bytes(play.CaptureRenderedFrame()!));
        play.Close();
        desk.Shot("built");
    }

    [AvaloniaFact]
    public async Task A_problem_is_explained_and_leads_to_its_room()
    {
        await using var desk = await Desk.OpenAsync();
        if (await Ggs.Compiler.Toolchain.LocateAsync() is { Found: null }) Assert.Skip("SDCC is not installed.");
        desk.Studio.Edit("break it", p => p.EditRoom("pump-hall", r => r with { Exits = [r.Exits[0] with { ToX = 0, ToY = 0 }] }));
        desk.Press(Key.F5);
        await desk.WaitAsync(() => desk.Studio.BuildWorked == false, "the build to fail", 60);
        Assert.Equal(Section.Build, desk.Studio.Section);
        desk.Shot("problems");
        desk.Click(desk.Window.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "Show me" && b.IsEffectivelyVisible));
        Assert.Equal("pump-hall", desk.Rooms.RoomId);
        Assert.Equal(Section.Rooms, desk.Studio.Section);
    }

    private static byte[] Bytes(WriteableBitmap picture)
    {
        var bytes = new MemoryStream();
        picture.Save(bytes, new PngBitmapEncoderOptions());
        return bytes.ToArray();
    }
}

/// <summary>Making things happen without code, and with it.</summary>
public class EventsTests
{
    private static void ChooseThing(Desk desk, string name)
    {
        desk.Rooms.Layer = Layer.Objects;
        desk.Settle();
        var list = desk.Get<ListBox>("Adding");
        desk.Click(list.ContainerFromIndex(desk.Rooms.AddableNames.ToList().IndexOf(name))!);
    }

    [AvaloniaFact]
    public async Task A_crate_is_added_moved_renamed_and_removed()
    {
        await using var desk = await Desk.OpenAsync();
        ChooseThing(desk, "Crate");
        desk.Drag((8, 8), (8, 8));
        var crate = Assert.Single(desk.Rooms.Room.Objects);
        Assert.Equal(("Crate", "crate", 8, 8), (crate.Name, crate.Kind, crate.X, crate.Y));
        desk.Drag((8, 8), (11, 10));
        Assert.Equal((11, 10), (desk.Rooms.Room.Objects[0].X, desk.Rooms.Room.Objects[0].Y));
        desk.Press(Key.Left);
        Assert.Equal(10, desk.Rooms.Room.Objects[0].X);
        desk.Rooms.ObjectName = "Heavy crate";
        desk.Shot("object");
        desk.Canvas.Focus();
        desk.Press(Key.Delete);
        Assert.Empty(desk.Rooms.Room.Objects);
        desk.Press(Key.Z, RawInputModifiers.Control);
        Assert.Equal("Heavy crate", desk.Rooms.Room.Objects[0].Name);
    }

    [AvaloniaFact]
    public async Task A_puzzle_is_made_with_no_code()
    {
        await using var desk = await Desk.OpenAsync();
        ChooseThing(desk, "Area");
        desk.Drag((12, 8), (13, 9));
        Assert.Equal(("Area", 12, 8, 2, 2), (desk.Rooms.Room.Triggers[0].Name, desk.Rooms.Room.Triggers[0].X, desk.Rooms.Room.Triggers[0].Y, desk.Rooms.Room.Triggers[0].Width, desk.Rooms.Room.Triggers[0].Height));
        desk.Rooms.AreaName = "Plate";
        ChooseThing(desk, "Crate");
        desk.Drag((8, 8), (8, 8));
        desk.Shot("puzzle-room");
        desk.Click(desk.Button("Make an event for it"));
        Assert.True(desk.Studio.IsEvents);
        var sheet = desk.Studio.Events.Sheet!;
        Assert.Equal("object-enters", sheet.Rules[0].When.Is);
        Assert.Equal(("Crate", "Plate"), (sheet.Rules[0].When["object"], sheet.Rules[0].When["trigger"]));

        desk.Studio.Events.AddPart(0, PartRole.Then, EventCatalogue.Find("add")!);
        desk.Studio.Events.AddPart(0, PartRole.If, EventCatalogue.Find("variable-is")!);
        desk.Settle();
        Assert.Equal("counter", Assert.Single(desk.Studio.Project.Variables).Name);
        var words = desk.Window.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible && t.AcceptsReturn);
        desk.Click(words);
        words.SelectAll();
        desk.Type("The door ");
        desk.Type("opens.");
        Assert.Equal("The door opens.", desk.Studio.Events.Sheet!.Rules[0].Then[0]["text"]);
        Assert.True(words.IsKeyboardFocusWithin, "typing must not lose the focus");
        desk.Shot("events");
        Assert.Contains("When Crate moves onto Plate, if counter is equal to 1, say \"The door opens.\", then add 1 to counter.", desk.Studio.Events.Reading);
        Assert.Empty(desk.Studio.Events.Problems);

        // Renaming keeps events pointing at the right thing.
        desk.Studio.Events.RenameVariable("counter", "Plates down");
        desk.Studio.Rooms.Chosen = new(Thing.Object, 0);
        desk.Studio.Rooms.ObjectName = "Box";
        Assert.Equal(("Box", "plates-down"), (desk.Studio.Events.Sheet!.Rules[0].When["object"], desk.Studio.Events.Sheet!.Rules[0].If[0]["variable"]));
        Assert.True(await desk.Studio.SaveAsync());
        Assert.Empty(ProjectStore.Load(desk.Folder).Diagnostics);
        var built = await desk.Studio.BuildAsync();
        Assert.True(built?.Succeeded, string.Join("\n", desk.Studio.Problems));
    }

    [AvaloniaFact]
    public async Task An_event_problem_leads_to_its_event()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Studio.Events.Add(desk.Rooms.RoomId);
        desk.Studio.Events.AddPart(0, PartRole.Then, EventCatalogue.Find("script")!);
        desk.Settle();
        desk.Shot("events-problem");
        desk.Studio.Section = Section.Rooms;
        await desk.Studio.BuildAsync();
        desk.Settle();
        Assert.True(desk.Studio.IsBuild);
        desk.Studio.GoTo(desk.Studio.Problems.First(p => p.Severity == Severity.Error));
        Assert.True(desk.Studio.IsEvents);
        Assert.NotEmpty(desk.Studio.Events.Problems);
    }

    [AvaloniaFact]
    public async Task A_script_is_written_built_and_its_error_found()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Studio.IsCode = true;
        desk.Settle();
        desk.Click(desk.Button("New script"));
        await desk.WaitAsync(() => desk.Studio.Code.File?.Name == "script", "the script");
        string path = Path.Combine(desk.Folder, "scripts", "script.c");
        var editor = desk.Get<AvaloniaEdit.TextEditor>("Script");
        desk.Shot("code");
        Assert.Contains("script_run", EventCatalogue.FunctionsIn(desk.Studio.Project));
        Assert.False(desk.Studio.Session!.IsChanged);

        editor.TextArea.Focus();
        editor.CaretOffset = editor.Document.TextLength;
        desk.Type("void broken(void) { nothing(); }");
        Assert.True(await desk.Studio.Code.WriteAsync());
        Assert.EndsWith("void broken(void) { nothing(); }", File.ReadAllText(path));
        desk.Press(Key.Z, RawInputModifiers.Control);
        Assert.DoesNotContain("broken", editor.Text);
        desk.Press(Key.Y, RawInputModifiers.Control);
        await desk.Studio.BuildAsync();
        desk.Settle();
        var error = desk.Studio.Problems.First(p => p.File == "scripts/script.c");
        desk.Studio.GoTo(error);
        desk.Settle();
        Assert.True(desk.Studio.IsCode);
        Assert.Equal(error.Line, editor.TextArea.Caret.Line);

        // A change made by another program is not written over without asking, and is used by the next build.
        File.WriteAllText(path, "#include \"ggs.h\"\nvoid elsewhere(void) { ggs_wait(1); }\n");
        Assert.True((await desk.Studio.BuildAsync())?.Succeeded, string.Join("\n", desk.Studio.Problems));
    }

    [Fact]
    public void Code_help_only_names_what_the_engine_has()
    {
        string header = File.ReadAllText(Path.Combine(Ggs.Compiler.SupportLibrary.SourceFolder, "engine", "ggs_engine.h"));
        foreach (var (call, _) in CodeEditor.Calls.Where(c => !c.Item1.StartsWith("TILE_") && !c.Item1.StartsWith("AREA_"))) Assert.Contains(call.Split('(', '[')[0], header);
    }
}

/// <summary>Drawing, importing, and what it all takes up.</summary>
public class ArtTests
{
    private static async Task<Desk> OpenArtAsync()
    {
        var desk = await Desk.OpenAsync();
        desk.Press(Key.D2, RawInputModifiers.Control);
        Assert.True(desk.Studio.IsSprites);
        return desk;
    }

    private static void Stroke(Desk desk, params (int X, int Y)[] cells)
    {
        var canvas = desk.Get<ArtCanvas>();
        var points = cells.Select(c => desk.At(canvas, canvas.CentreOf(c.X, c.Y))).ToList();
        desk.Window.MouseMove(points[0]);
        desk.Window.MouseDown(points[0], MouseButton.Left);
        foreach (var p in points.Skip(1)) desk.Window.MouseMove(p);
        desk.Window.MouseUp(points[^1], MouseButton.Left);
        desk.Settle();
    }

    [AvaloniaFact]
    public async Task A_sprite_is_drawn_with_every_tool()
    {
        await using var desk = await OpenArtAsync();
        desk.Shot("sprite");
        desk.Click(desk.Button("New sprite"));
        var art = desk.Studio.Art;
        Assert.Equal(("sprite", 1), (art.Id, art.Count));
        desk.Click(desk.Get<PaletteGrid>("Palette"), desk.Get<PaletteGrid>("Palette").CentreOf(9));
        Stroke(desk, (2, 2), (10, 6));
        Assert.All(RoomEdit.Line(2, 2, 10, 6), c => Assert.Equal(9, art.Pixels[c.Y * 16 + c.X]));
        desk.Press(Key.Z, RawInputModifiers.Control);
        Assert.All(art.Pixels, p => Assert.Equal(0, p));
        art.Tool = ArtTool.Rectangle;
        Stroke(desk, (1, 1), (14, 14));
        Assert.Equal((9, 0, 9), (art.Pixels[17], art.Pixels[34], art.Pixels[14 * 16 + 14]));
        art.Colour = 5;
        art.Tool = ArtTool.Fill;
        Stroke(desk, (5, 5));
        Assert.Equal((5, 0), (art.Pixels[34], art.Pixels[0]));
        art.Tool = ArtTool.Line;
        art.Colour = 13;
        Stroke(desk, (2, 13), (13, 2));
        Assert.Equal(13, art.Pixels[2 * 16 + 13]);
        // The same from the keyboard: move, draw, and take a colour.
        desk.Get<ArtCanvas>().Focus();
        desk.Press(Key.B);
        for (int i = 0; i < 15; i++) { desk.Press(Key.Left); desk.Press(Key.Up); }
        desk.Press(Key.Enter);
        Assert.Equal(13, art.Pixels[0]);
        desk.Press(Key.X);
        Assert.Equal((0, 13), (art.Pixels[0], art.Pixels[15]));
        desk.Click(desk.Button("Copy"));
        Assert.Equal((2, 1), (art.Count, art.Index));
        desk.Press(Key.Y);
        desk.Click(desk.Button("Add this frame"));
        Assert.Equal([new(0), new(1)], art.Steps);
        desk.Click(desk.Button("Mirror"));
        Assert.True(art.Steps[1].FlipX);
        desk.Shot("sprite-drawn");
        Assert.True(await desk.Studio.SaveAsync());
        Assert.Empty(ProjectStore.Load(desk.Folder).Diagnostics);
    }

    [AvaloniaFact]
    public async Task Tiles_are_drawn_named_and_used_in_a_room()
    {
        await using var desk = await Desk.OpenAsync();
        int before = desk.Rooms.Tileset.Tiles.Length;
        desk.Click(desk.Button("Draw a new tile"));
        var art = desk.Studio.Art;
        Assert.Equal((true, before), (desk.Studio.IsSprites && art.IsTiles, art.Index));
        art.Colour = 6;
        art.Tool = ArtTool.Fill;
        Stroke(desk, (3, 3));
        var name = desk.Get<TextBox>("TileName");
        name.Focus();
        desk.Type("Floor plate");
        desk.Press(Key.Enter);
        Assert.Equal("floor-plate", art.TileName);
        art.TileSolid = true;
        art.GearRed = 15;
        art.MatchMasterSystem();
        Assert.Equal((15, 3), (art.GearRed, art.MasterRed));
        desk.Shot("tile");
        desk.Studio.Section = Section.Rooms;
        desk.Rooms.Layer = Layer.Tiles;
        desk.Settle();
        desk.Click(desk.Get<TilePicker>(), desk.Get<TilePicker>().CentreOf(before));
        desk.Drag((4, 4), (6, 4));
        Assert.Equal(before, desk.Rooms.Room[5, 4].Index);
        desk.Studio.Session!.Undo();
        Assert.NotEqual(before, desk.Rooms.Room[5, 4].Index);
    }

    [AvaloniaFact]
    public async Task A_picture_is_previewed_then_added()
    {
        await using var desk = await OpenArtAsync();
        var rgba = new byte[64 * 48 * 4];
        for (int i = 0; i < 64 * 48; i++) { var (x, y) = (i % 64, i / 64); (rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]) = ((byte)(x * 4), (byte)(90 + y * 3), (byte)(200 - x), 255); }
        var dialog = new ImportDialog(desk.Studio, "Sea wall", Pictures.Read(PngImage.EncodeRgba(64, 48, rgba))!, tiles: true) { Use = 1 };
        var shown = desk.Studio.Shell.ShowDialogAsync(dialog);
        await desk.WaitAsync(() => dialog.CanAdd && dialog.Result is not null, "the preview");
        dialog.Mix = true;
        await desk.WaitAsync(() => dialog.CanAdd, "the preview");
        desk.Shot("import");
        desk.Click(desk.Button("Add to the project"));
        await shown;
        Assert.Equal("sea-wall", desk.Studio.Art.Id);
        Assert.InRange(desk.Studio.Project.Tilesets["sea-wall"].Tiles.Length, 8, 48);
        desk.Settle();
        desk.Shot("imported");
        desk.Studio.Rooms.TilesetIndex = desk.Studio.Rooms.TilesetNames.ToList().IndexOf("sea-wall");
        Assert.Equal("sea-wall", desk.Rooms.Room.Tileset);
    }

    [AvaloniaFact]
    public async Task A_new_kind_of_object_is_made_and_the_budget_follows()
    {
        await using var desk = await Desk.OpenAsync();
        await desk.WaitAsync(() => desk.Studio.HasBudget, "the budget");
        BudgetLine Line(string name) => desk.Studio.Budget.First(b => b.Name == name);
        Assert.Equal(2, Line("Sprites on a line").Used);
        desk.Rooms.Layer = Layer.Objects;
        desk.Settle();
        ScreensTests.AddReady(desk, "Something else");
        Assert.True(desk.Rooms.HasKind);
        desk.Rooms.KindName = "Barrel";
        desk.Rooms.KindPushable = true;
        for (int i = 0; i < 4; i++) desk.Drag((10, 4 + i * 2), (10, 4 + i * 2));
        Assert.Equal(["Barrel", "Barrel 2", "Barrel 3", "Barrel 4"], desk.Rooms.Room.Objects.Select(o => o.Name));
        // Those that rest are drawn with the background, so the player and two that move count.
        await desk.WaitAsync(() => Line("Sprites on a line").Used == 6, "the budget to follow");
        desk.Rooms.KindPushable = false;
        await desk.WaitAsync(() => Line("Sprites on a line").Used <= 4, "the budget to follow");
        desk.Rooms.KindMoves = (int)Movement.Wander;
        await desk.WaitAsync(() => Line("Sprites on a line").Used == 10, "the budget to follow");
        Assert.Equal(BudgetLevel.Over, Line("Sprites on a line").Level);
        desk.Shot("budget");

        var built = (await desk.Studio.BuildAsync())!.Report!;
        await desk.WaitAsync(() => desk.Studio.Budget.Any(b => b.Name == "Code") && !Line("Code").Text.Contains("last"), "the budget of the build");
        Assert.Equal((built.BackgroundTiles, built.SpriteTiles, built.CodeUsed, built.RamUsed), (Line("Background tiles").Used, Line("Sprite tiles").Used, Line("Code").Used, Line("Work RAM").Used));
        Assert.Equal(32 + 16 * built.DataBanks.Count, Line("ROM").Used);
        desk.Studio.Section = Section.Build;
        desk.Shot("budget-build");
        Avalonia.Application.Current!.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
        foreach (var (section, name) in new[] { (Section.Sprites, "sprite-light"), (Section.Events, "events-light"), (Section.Code, "code-light") })
        {
            if (section == Section.Events) desk.Studio.Events.Add("porch");
            desk.Studio.Section = section;
            desk.Shot(name);
        }
        Avalonia.Application.Current!.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
    }
}
