using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.App.Theme;
using Ggs.App.Views;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Tests;

/// <summary>Marks on the sections, the undo history, groups of tiles, where things are used, the short budget, the colour grid, the small bar and the colours of a rule.</summary>
public class FinderTests
{
    private static IEnumerable<T> All<T>(Desk desk) where T : Control => desk.Window.GetVisualDescendants().OfType<T>().Where(c => c.IsEffectivelyVisible);
    private static RadioButton Nav(Desk desk, string name) => All<RadioButton>(desk).First(b => b.Classes.Contains("nav") && b.Content as string == name);
    private static string Tip(Control c) => (string)ToolTip.GetTip(c)!;

    // ---- 2. Marks on the section buttons

    [AvaloniaFact]
    public async Task A_section_with_a_problem_is_marked_and_says_what_it_is()
    {
        await using var desk = await Desk.OpenAsync(s => s.Theme = LookChoice.Glass);
        string[] sections = ["Rooms", "Sprites", "Events", "Music", "Screens", "Code", "Build"];
        string[] Marked() => [.. sections.Where(s => Nav(desk, s).Classes is var c && (c.Contains("wrong") || c.Contains("warned")))];
        await desk.WaitAsync(() => desk.Studio.HasBudget, "the first look");
        Assert.Empty(Marked());
        Assert.Equal("Events (Ctrl+3)", Tip(Nav(desk, "Events")));
        Assert.Equal("Build (Ctrl+7)", Tip(Nav(desk, "Build")));

        string room = desk.Rooms.RoomId;
        desk.Studio.Events.Add(room);
        desk.Studio.Edit("Break it", p => p.EditRoom(room, r => r with { Music = "nowhere" }));
        desk.Studio.Events.ChooseWhen(0, EventCatalogue.Find("player-uses")!);
        desk.Studio.Events.SetField(0, PartRole.When, 0, "object", "nobody");
        await desk.WaitAsync(() => Marked().Length == 2, "the marks");
        Assert.Equal(["Rooms", "Events"], Marked());
        Assert.Contains("1 problem: ", Tip(Nav(desk, "Rooms")));
        Assert.Contains("nowhere", Tip(Nav(desk, "Rooms")));
        Assert.Contains("nowhere", AutomationProperties.GetHelpText(Nav(desk, "Rooms")));
        var dot = Nav(desk, "Rooms").GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().First(p => p.Classes.Contains("dot"));
        Assert.True(dot.IsEffectivelyVisible && dot.Bounds.Width >= 8);
        Assert.False(Nav(desk, "Music").GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().First(p => p.Classes.Contains("dot")).IsVisible);
        desk.Shot("finder-marks");

        // Inside the section, the list of its problems is one click away, and each leads to its cause.
        desk.Studio.Section = Section.Rooms; desk.Settle();
        var here = desk.Get<Button>("Here");
        Assert.Equal("1 problem here", desk.Studio.ProblemsHereText);
        desk.Click(here);
        var list = (StackPanel)((ScrollViewer)((Flyout)here.Flyout!).Content!).Content!;
        Assert.Equal("nowhere", Assert.IsType<Diagnostic>(Assert.Single(list.Children).DataContext).Message.Split('"')[3]);
        here.Flyout!.Hide();

        desk.Studio.Session!.GoTo(0);
        await desk.WaitAsync(() => Marked().Length == 0, "the marks to go");
        Assert.DoesNotContain(All<Button>(desk), b => b.Name == "Here");
    }

    [AvaloniaFact]
    public async Task Every_problem_belongs_to_a_section()
    {
        await using var desk = await Desk.OpenAsync();
        var s = desk.Studio;
        Section Of(string file, string code = "GGS000") => s.SectionOf(new(Severity.Error, code, "x", file));
        Assert.Equal([Section.Rooms, Section.Rooms, Section.Sprites, Section.Sprites, Section.Events, Section.Music, Section.Music, Section.Code, Section.Rooms, Section.Events],
            [Of("rooms/a.json"), Of("objects/a.json"), Of("sprites/a.json"), Of("tiles/a.json"), Of("events/a.json"), Of("music/a.json"), Of("sounds/a.json"), Of("scripts/a.c"), Of(ProjectStore.ProjectFile), Of(ProjectStore.ProjectFile, "GGS164")]);
        Assert.Equal(Section.Screens, s.SectionOf(new(Severity.Error, "GGS192", $"{Screen.Name(ScreenKind.Title)}: it is full", ProjectStore.ProjectFile)));
        Assert.Equal(Section.Build, s.SectionOf(new(Severity.Error, "GGS299", "x")));
    }

    // ---- 3. The undo history

    [AvaloniaFact]
    public async Task The_history_tells_every_change_and_goes_to_any_of_them()
    {
        await using var desk = await Desk.OpenAsync(s => s.Theme = LookChoice.Glass);
        var button = desk.Get<Button>("PastButton");
        Assert.False(button.IsEnabled);
        desk.Rooms.Brush = new(1);
        desk.Drag((3, 3), (6, 3)); // the first stroke in a project goes all the way, and is a step of its own
        Assert.Equal([1, 1, 1, 1], Enumerable.Range(3, 4).Select(x => desk.Rooms.Room[x, 3].Index));
        Assert.False(desk.Studio.Session!.IsGrouping);
        desk.Studio.Edit("Rename the game", p => p with { Settings = p.Settings with { Name = "Second" } });
        desk.Rooms.Tool = Tool.Erase;
        desk.Drag((3, 3), (4, 3));
        desk.Settle();
        Assert.True(button.IsEnabled);
        desk.Click(button);
        var view = (PastView)((Flyout)button.Flyout!).Content!;
        var list = view.GetVisualDescendants().OfType<ListBox>().First();
        PastLine[] Lines() => [.. list.ItemsSource!.Cast<PastLine>()];
        Assert.Equal(["Erase", "Rename the game", "Paint", "Before these changes"], Lines().Select(l => l.Words));
        string room = desk.Rooms.Room.Name;
        Assert.Equal([room, "", room, ""], Lines().Select(l => l.Where));
        Assert.Equal(["Now", "", "", "Saved"], Lines().Select(l => l.Mark));
        if (TopLevel.GetTopLevel(view) is { } popup) Shots.Save(popup, "finder-past");

        list.SelectedIndex = 2; desk.Settle(); // just after the painting
        Assert.Equal("Tide house", desk.Studio.ProjectName);
        Assert.Equal(1, desk.Rooms.Room[4, 3].Index);
        Assert.Equal(["Undone", "Undone", "Now", "Saved"], Lines().Select(l => l.Mark));
        Assert.Equal(2, list.SelectedIndex);
        list.SelectedIndex = 0; desk.Settle();
        Assert.Equal("Second", desk.Studio.ProjectName);
        Assert.NotEqual(1, desk.Rooms.Room[4, 3].Index);
        list.SelectedIndex = 3; desk.Settle();
        Assert.False(desk.Studio.Session!.IsChanged);
        Assert.Equal("Before these changes, now, saved", Lines()[3].ToString());
        button.Flyout!.Hide(); desk.Settle();
        desk.Press(Key.Y, RawInputModifiers.Control);
        Assert.Equal(1, desk.Studio.Session.Done);
        // From the search as well.
        desk.Studio.History.Execute(); desk.Settle();
        Assert.True(button.Flyout.IsOpen);
        button.Flyout.Hide();
    }

    [AvaloniaFact]
    public async Task A_long_history_opens_quickly()
    {
        await using var desk = await Desk.OpenAsync();
        string room = desk.Rooms.RoomId;
        for (int i = 0; i < 500; i++) { int n = i; desk.Studio.Session!.Apply("Paint", p => p.EditRoom(room, r => RoomEdit.Paint(r, [(n % 10, 3)], new(n / 10 % 2)))); }
        desk.Settle();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        desk.Studio.History.Execute(); desk.Settle();
        Assert.True(clock.ElapsedMilliseconds < 1500, $"{clock.ElapsedMilliseconds} ms to open");
        desk.Get<Button>("PastButton").Flyout!.Hide();
    }

    // ---- 4. Groups of tiles

    [AvaloniaFact]
    public async Task Tiles_become_a_group_that_is_placed_in_one_click()
    {
        await using var desk = await Desk.OpenAsync(s => s.Theme = LookChoice.Glass);
        desk.Rooms.Layer = Layer.Tiles;
        desk.Rooms.Brush = new(1);
        desk.Drag((3, 3), (5, 3)); desk.Drag((3, 4), (3, 4));
        Assert.DoesNotContain(All<Button>(desk), b => b.Name == "KeepGroup");
        desk.Rooms.Tool = Tool.Select;
        desk.Drag((3, 3), (5, 4));
        desk.Click(desk.Get<Button>("KeepGroup"));
        var group = Assert.Single(desk.Rooms.Groups);
        Assert.Equal((3, 2), (group.Width, group.Height));
        Assert.Equal((0, Tool.Paint), (desk.Rooms.Group, desk.Rooms.Tool));
        var name = desk.Get<TextBox>("GroupName");
        Assert.True(name.IsFocused);
        name.Text = "Tree"; desk.Press(Key.Enter);
        Assert.Equal("Tree", Assert.Single(desk.Rooms.Groups).Name);
        Assert.Equal("Tree, 3 by 2 tiles", desk.Rooms.BrushText);

        desk.Drag((8, 6));
        for (int y = 0; y < 2; y++) for (int x = 0; x < 3; x++) Assert.Equal(group.Tiles[y * 3 + x], desk.Rooms.Room[8 + x, 6 + y]);
        Assert.Equal("Place Tree", desk.Studio.Session!.UndoLabel);
        desk.Shot("finder-group");
        desk.Press(Key.Z, RawInputModifiers.Control);
        Assert.NotEqual(group.Tiles[0], desk.Rooms.Room[8, 6]);

        // Flipped, it is still the same group. The same tile as before puts it down.
        desk.Rooms.FlipBrush(across: true);
        Assert.Equal(0, desk.Rooms.Group);
        Assert.Equal(group.Tiles[2] with { FlipX = true }, desk.Rooms.Stamp!.Tiles[0]);
        var picker = desk.Get<TilePicker>();
        desk.Click(picker, picker.CentreOf(1));
        Assert.Null(desk.Rooms.Stamp);
        Assert.Equal(-1, desk.Rooms.Group);

        desk.Rooms.Group = 0; desk.Settle();
        desk.Click(desk.Get<Button>("DeleteGroup"));
        Assert.Empty(desk.Rooms.Groups);
        Assert.Null(desk.Rooms.Stamp);
        desk.Press(Key.Z, RawInputModifiers.Control);
        Assert.Single(desk.Rooms.Groups);
        // Taken back to before it was made while it is in hand, it is no longer in hand.
        desk.Rooms.Group = 0;
        desk.Studio.Session.GoTo(0); desk.Settle();
        Assert.Null(desk.Rooms.Stamp);
    }

    [AvaloniaFact]
    public async Task A_group_is_not_carried_into_a_room_with_other_tiles()
    {
        await using var desk = await Desk.OpenAsync();
        string first = desk.Rooms.RoomId;
        desk.Studio.Edit("Group", p => ArtEdit.AddGroup(p, p.Rooms[first].Tileset, "House", new(2, 1, [new(1), new(1)], [null, null])));
        desk.Studio.Art.Open(desk.Rooms.Room.Tileset, true); desk.Studio.Art.NewTileset();
        string set = desk.Studio.Art.Id;
        desk.Rooms.Open(first); desk.Rooms.AddRoom();
        string second = desk.Rooms.RoomId;
        desk.Rooms.Group = 0;
        desk.Rooms.Open(first);
        Assert.Equal(0, desk.Rooms.Group); // the same set, so it stays in hand
        desk.Studio.Edit("Other tiles", p => ArtEdit.ChangeTileset(p, second, set));
        desk.Rooms.Open(second);
        Assert.Null(desk.Rooms.Stamp);
        Assert.Empty(desk.Rooms.Groups);
        desk.Settle();
    }

    // ---- 5. Where something is used

    [AvaloniaFact]
    public async Task Uses_are_listed_and_each_is_a_click_away()
    {
        await using var desk = await Desk.OpenAsync(s => s.Theme = LookChoice.Glass, project: false);
        string folder = Directory.CreateTempSubdirectory("ggs-fair").FullName;
        string fair = Path.Combine(Root(), "samples", "clockwork-fair");
        foreach (string file in Directory.EnumerateFiles(fair, "*", SearchOption.AllDirectories).Where(f => !f.Contains(".ggs", StringComparison.Ordinal)))
        {
            string to = Path.Combine(folder, Path.GetRelativePath(fair, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }
        Assert.Null(await desk.Studio.OpenAsync(folder)); desk.Settle();
        var p = desk.Studio.Project;
        string kind = p.Objects.Keys.First(k => Uses.Of(p, Sought.Kind, k) is var u && u.Any(x => x.Place == UsePlace.Room) && u.Any(x => x.Place == UsePlace.Event));
        desk.Rooms.OpenKind(kind); desk.Settle();
        desk.Click(desk.Get<Button>("KindUses"));
        var rows = All<UseRow>(desk).ToArray();
        Assert.Equal(Uses.Of(p, Sought.Kind, kind).Length, rows.Length);
        Assert.Contains("Click", desk.Get<TextBlock>("UsesSummary").Text);
        desk.Shot("finder-uses");

        var use = (Use)rows.First(r => ((Use)r.DataContext!).Place == UsePlace.Room).DataContext!;
        desk.Click(rows.First(r => ReferenceEquals(r.DataContext, use)).GetVisualDescendants().OfType<Button>().First());
        Assert.Empty(All<UseRow>(desk));
        Assert.Equal(use.Id, desk.Rooms.RoomId);
        Assert.Equal(kind, desk.Rooms.Room.Objects[desk.Rooms.Chosen.Index].Kind);

        desk.Press(Key.F, RawInputModifiers.Control | RawInputModifiers.Shift); // for what is chosen now
        var second = All<UseRow>(desk).First(r => ((Use)r.DataContext!).Place == UsePlace.Event);
        var rule = (Use)second.DataContext!;
        desk.Click(second.GetVisualDescendants().OfType<Button>().First()); desk.Settle();
        Assert.Equal((Section.Events, rule.Id), (desk.Studio.Section, desk.Studio.Events.SheetId));
        desk.Shot("finder-rules");

        // Every kind of place can be gone to.
        foreach (var u in p.Sprites.Keys.SelectMany(s => Uses.Of(p, Sought.Sprite, s)).Concat(p.Sounds.Keys.SelectMany(s => Uses.Of(p, Sought.Sound, s))).Concat(p.Variables.SelectMany(v => Uses.Of(p, Sought.Variable, v.Name))).DistinctBy(u => (u.Place, u.Id)))
        {
            desk.Studio.GoTo(u); desk.Settle();
            Assert.Equal(u.Place switch { UsePlace.Event or UsePlace.Person => Section.Events, UsePlace.Screen or UsePlace.OnScreen => Section.Screens, UsePlace.Code => Section.Code, _ => Section.Rooms }, desk.Studio.Section);
            if (u.Place == UsePlace.Screen) Assert.Equal(u.Name, desk.Studio.Screens.Title);
        }
        desk.Studio.Session!.MarkSaved(desk.Studio.Project);
        Directory.Delete(folder, true);
    }

    [AvaloniaFact]
    public async Task Something_unused_says_so()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Studio.Section = Section.Music;
        desk.Studio.Music.NewSound(); desk.Settle();
        desk.Click(desk.Get<Button>("TuneUses"));
        Assert.StartsWith("Nothing uses it", desk.Get<TextBlock>("UsesSummary").Text);
        Assert.Empty(All<UseRow>(desk));
        desk.Press(Key.Escape);
        desk.Studio.Section = Section.Sprites; desk.Settle();
        desk.Click(desk.Get<Button>("ArtUses"));
        Assert.Contains(All<UseRow>(desk), r => ((Use)r.DataContext!).Place == UsePlace.Player);
    }

    private static string Root()
    {
        var at = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(at!.FullName, "global.json"))) at = at.Parent;
        return at.FullName;
    }

    // ---- 6. The short hardware budget

    [AvaloniaFact]
    public async Task The_budget_is_one_line_until_something_is_close_to_a_limit()
    {
        await using var desk = await Desk.OpenAsync(s => s.Theme = LookChoice.Glass);
        Fold Budget() => All<Fold>(desk).First(f => f.Key is "budget" or "budget-all");
        int Bars() => All<BudgetPanel>(desk).First().GetVisualDescendants().OfType<ProgressBar>().Count(b => b.IsEffectivelyVisible);
        await desk.WaitAsync(() => desk.Studio.HasBudget, "the budget");
        Assert.Equal("Hardware: all within limits", Budget().Header);
        Assert.Equal(0, Bars());
        desk.Shot("finder-budget");
        string room = desk.Rooms.RoomId;
        desk.Studio.Edit("Crowd", p =>
        {
            p = p with { Objects = p.Objects.SetItem("crate", new("Crate", p.Settings.Player.Sprite)) };
            return p.EditRoom(room, r => r with { Objects = [.. Enumerable.Range(0, 5).Select(i => new PlacedObject($"Crate {i}", "crate", 1 + i * 2, 4))] });
        });
        await desk.WaitAsync(() => Bars() > 0, "what is too much");
        Assert.StartsWith("Hardware: ", (string)Budget().Header!);
        Assert.DoesNotContain("within", (string)Budget().Header!);
        Assert.Equal(desk.Studio.Budget.Count(l => l.Level == BudgetLevel.Over || l.Level == BudgetLevel.Close && l.Advice is not null), Bars());
        desk.Shot("finder-budget-tight");
        desk.Click(Budget().GetVisualDescendants().OfType<Button>().First(b => b.Name == "PART_Head"));
        Assert.Equal("Hardware budget", Budget().Header);
        Assert.True(Bars() >= desk.Studio.Budget.Length - 2);
        // The build page shows everything from the start, each thing once.
        desk.Studio.Section = Section.Build; desk.Settle();
        Assert.True(Budget().IsOpen);
        Assert.Equal(desk.Studio.Budget.Length + desk.Studio.ColourBudget.Length, Bars());
        desk.Studio.Section = Section.Rooms; desk.Settle();
        Assert.True(Budget().IsOpen); // as it was left
    }

    // ---- 7. The colour grid

    [AvaloniaFact]
    public async Task Every_colour_can_be_clicked_and_the_sliders_are_a_switch_away()
    {
        await using var desk = await Desk.OpenAsync(s => s.Theme = LookChoice.Glass);
        desk.Studio.Section = Section.Sprites; desk.Settle();
        var art = desk.Studio.Art;
        art.Colour = 3;
        var gear = desk.Get<ColourGrid>("GearGrid");
        foreach (var c in new Rgb[] { new(0, 0, 0), new(255, 255, 255), new(51, 204, 119), new(238, 17, 0) })
        {
            desk.Click(gear, gear.CentreOfBlue(c.B / 17));
            desk.Click(gear, gear.CentreOf(c));
            Assert.Equal(c, art.ColourOn(Target.GameGear));
        }
        Assert.Equal("Red 14, green 1, blue 0", art.GearText);
        var master = desk.Get<ColourGrid>("MasterGrid");
        master.BringIntoView(); desk.Settle();
        var seen = new HashSet<Rgb>();
        for (int i = 0; i < 64; i++)
        {
            Rgb c = new((byte)(i % 4 * 85), (byte)(i / 4 % 4 * 85), (byte)(i / 16 * 85));
            desk.Click(master, master.CentreOf(c));
            seen.Add(art.ColourOn(Target.MasterSystem));
            Assert.Equal(c, art.ColourOn(Target.MasterSystem));
        }
        Assert.Equal(64, seen.Count);
        desk.Shot("finder-colours");
        // Keys walk over the grid.
        desk.Click(gear, gear.CentreOf(new(0, 0, 0)));
        desk.Press(Key.Right); desk.Press(Key.Down); desk.Press(Key.PageUp); desk.Press(Key.Left); desk.Press(Key.Left);
        Assert.Equal(new Rgb(0, 17, 17), art.ColourOn(Target.GameGear));

        Assert.False(art.ColourSliders);
        desk.Click(All<RadioButton>(desk).First(b => b.Content as string == "Sliders"));
        Assert.True(desk.Studio.Settings.ColourSliders);
        Assert.Empty(All<ColourGrid>(desk));
        Assert.Equal(6, All<Slider>(desk).Count());
        desk.Shot("finder-sliders");
        desk.Click(All<RadioButton>(desk).First(b => b.Content as string == "All colours"));
        Assert.Equal(2, All<ColourGrid>(desk).Count());
    }

    [AvaloniaFact]
    public async Task A_drag_over_the_grid_is_one_change()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Studio.Section = Section.Sprites; desk.Settle();
        var gear = desk.Get<ColourGrid>("GearGrid");
        gear.BringIntoView(); desk.Settle();
        int before = desk.Studio.Session!.Done;
        for (int press = 1; press <= 2; press++)
        {
            desk.Window.MouseDown(desk.At(gear, gear.CentreOf(new(17, 17, 0))), MouseButton.Left);
            foreach (byte r in new byte[] { 34, 68, 119 }) desk.Window.MouseMove(desk.At(gear, gear.CentreOf(new(r, (byte)(17 * press), 0))));
            desk.Window.MouseUp(desk.At(gear, gear.CentreOf(new(119, 17, 0))), MouseButton.Left);
            desk.Settle();
            Assert.Equal(before + press, desk.Studio.Session.Done);
        }
    }

    // ---- 8. The section bar

    [AvaloniaFact]
    public async Task The_section_bar_can_be_icons_alone()
    {
        await using var desk = await Desk.OpenAsync(s => s.Theme = LookChoice.Glass);
        double wide = desk.Get<DockPanel>("Sections").Bounds.Width, centre = All<CentreView>(desk).First().Bounds.Width;
        desk.Studio.Commands.First(c => c.Title.StartsWith("Show only icons", StringComparison.Ordinal)).Execute(); desk.Settle(); desk.Settle();
        Assert.True(desk.Studio.Settings.SmallBar);
        var bar = desk.Get<DockPanel>("Sections");
        Assert.True(bar.Bounds.Width < wide - 20, $"{bar.Bounds.Width} and {wide}");
        Assert.True(All<CentreView>(desk).First().Bounds.Width > centre + 10);
        Assert.DoesNotContain(bar.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible);
        Assert.Equal(7, bar.GetVisualDescendants().OfType<Icon>().Count(i => i.IsEffectivelyVisible));
        Assert.Equal("Music (Ctrl+4)", Tip(Nav(desk, "Music")));
        desk.Click(Nav(desk, "Music"));
        Assert.Equal(Section.Music, desk.Studio.Section);
        desk.Shot("finder-small-bar");
        var dialog = new PreferencesDialog(desk.Studio) { SmallBar = false };
        desk.Settle(); desk.Settle();
        Assert.False(dialog.SmallBar);
        Assert.Equal(wide, desk.Get<DockPanel>("Sections").Bounds.Width);
    }

    // ---- 9. Colours in events

    [AvaloniaFact]
    public async Task When_if_and_then_have_their_own_colours_that_can_be_read_in_every_theme()
    {
        var look = ((App)Application.Current!).Look;
        foreach (var variant in Looks.BuiltIn)
        {
            var p = look.Palette(variant);
            Assert.Equal(3, p.Parts.Values.Distinct().Count());
            foreach (var (part, colour) in p.Parts)
                foreach (string surface in new[] { "Panel", "Raised" })
                    Assert.All(p.Seen(surface), s => Assert.True(Theme.Palette.Contrast(colour, s) >= 4.5, $"{part} on {surface} in {variant}"));
        }
        await using var desk = await Desk.OpenAsync(s => s.Theme = LookChoice.Dark);
        desk.Studio.Events.Add(desk.Rooms.RoomId);
        desk.Studio.Events.AddPart(0, PartRole.If, EventCatalogue.Find("has-save")!);
        desk.Settle();
        Color Of(string word) => ((ISolidColorBrush)All<TextBlock>(desk).First(t => t.Classes.Contains("word") && t.Text == word).Foreground!).Color;
        var parts = look.Palette(desk.Window.ActualThemeVariant).Parts;
        Assert.Equal([parts["When"], parts["If"], parts["Then"]], [Of("When"), Of("If"), Of("Then")]);
        desk.Shot("finder-event");
    }

    [AvaloniaTheory]
    [InlineData(LookChoice.Light)]
    [InlineData(LookChoice.Dark)]
    public async Task It_all_fits_in_a_small_window(LookChoice look)
    {
        await using var desk = await Desk.OpenAsync(s => { s.Theme = look; s.SmallBar = look == LookChoice.Dark; });
        (desk.Window.Width, desk.Window.Height) = (900, 600);
        desk.Settle();
        desk.Studio.Edit("Group", p => ArtEdit.AddGroup(p, desk.Rooms.Room.Tileset, "Wide house", new(3, 2, [new(1), new(0), new(1), new(1), new(1), new(1)], [.. new bool?[6]])));
        desk.Rooms.Layer = Layer.Tiles; desk.Rooms.Group = 0; desk.Settle();
        desk.Shot($"finder-small-rooms-{look}");
        foreach (var section in new[] { Section.Sprites, Section.Events })
        {
            desk.Studio.Section = section;
            if (section == Section.Events) desk.Studio.Events.Add(desk.Rooms.RoomId);
            desk.Settle(); desk.Settle();
            desk.Shot($"finder-small-{section}-{look}");
        }
        var past = desk.Get<Button>("PastButton");
        Assert.True(past.IsEffectivelyVisible);
        // Words in the header are whole, or not there.
        var steps = desk.Get<StackPanel>("Steps");
        double shown = desk.Get<Button>("SearchBox").TranslatePoint(default, desk.Window)!.Value.X;
        Assert.All(steps.Children.Where(c => c.IsVisible), c => Assert.True(c.TranslatePoint(new(c.Bounds.Width, 0), desk.Window)!.Value.X <= shown, $"{c.Name} is cut off"));
    }
}
