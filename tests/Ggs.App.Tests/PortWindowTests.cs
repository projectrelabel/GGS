using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.App.Views;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Tests;

public class PortWindowTests
{
    /// <summary>A made-up title screen of 200 x 150 dots, shown three times as large between black bars.</summary>
    private static byte[] Screenshot()
    {
        const int w = 200, h = 150, times = 3, bar = 30;
        Rgb[] colours = [new(0x20, 0x28, 0x58), new(0xe8, 0xc0, 0x60), new(0x90, 0x48, 0x40), new(0x48, 0x70, 0xa8)];
        byte Dot(int x, int y)
        {
            if (y > 110 + (int)(6 * Math.Sin(x / 9.0))) return (byte)((x / 3 + y / 2) % 5 == 0 ? 0 : 3);
            if (x is > 20 and < 180 && y is > 24 and < 56 && (x - 20) % 20 is > 2 and < 16 && ((x - 20) % 20 < 8 || (y - 24) % 14 < 6)) return 1;
            int dx = x - 100, dy = y - 88;
            return (byte)(dx * dx + dy * dy < 260 ? 2 : (x * 7 + y * 13) % 97 == 0 ? 1 : 0);
        }
        int pw = w * times + 2 * bar, ph = h * times;
        var rgba = new byte[pw * ph * 4];
        for (int i = 0; i < pw * ph; i++)
        {
            int x = i % pw - bar, y = i / pw;
            var c = x >= 0 && x < w * times ? colours[Dot(x / times, y / times)] : new(0, 0, 0);
            (rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]) = (c.R, c.G, c.B, 255);
        }
        return PngImage.EncodeRgba(pw, ph, rgba);
    }

    private static T Find<T>(Window window, string name) where T : Control => window.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    private static async Task<(Desk, PortWindow, PortTool)> OpenAsync(Action<Services.AppSettings>? settings = null)
    {
        var desk = await Desk.OpenAsync(settings);
        desk.Press(Key.P, RawInputModifiers.Control);
        var window = desk.Window.PortWindow!;
        return (desk, window, (PortTool)window.DataContext!);
    }

    private static Task ReadyAsync(Desk desk, PortTool tool) => desk.WaitAsync(() => !tool.IsWorking && tool.Result is not null, "the result");
    private static void Click(Desk desk, Window window, Control control)
    {
        var p = control.TranslatePoint(new(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseMove(p); window.MouseDown(p, MouseButton.Left); window.MouseUp(p, MouseButton.Left);
        desk.Settle();
    }

    [AvaloniaTheory]
    [InlineData("dark", 100)]
    [InlineData("light", 100)]
    [InlineData("glass", 150)]
    public async Task A_screenshot_becomes_the_title_screen(string look, int scale)
    {
        var (desk, window, tool) = await OpenAsync(s => { s.Scale = scale; if (look == "light") s.Theme = Services.LookChoice.Light; if (look == "glass") s.Theme = Services.LookChoice.Glass; });
        await using var _ = desk;
        Assert.False(tool.CanAdd);
        Shots.Save(window, $"port-empty-{look}");
        tool.Load("Moonrise.png", Screenshot());
        Assert.Equal(new(30, 0, 600, 450), tool.Part); // without the bars
        await ReadyAsync(desk, tool);
        Assert.Equal(3, tool.PixelSize);
        Assert.Contains("200 x 150", tool.Found);
        desk.Settle();
        Shots.Save(window, $"port-title-{look}");
        Click(desk, window, Find<Button>(window, "AddButton"));
        Assert.Contains("title screen now", tool.Message);
        var p = desk.Studio.Project;
        var title = p.Screens[ScreenKind.Title];
        Assert.Equal(("", "Moonrise"), (title.Heading, p.Rooms[title.Room!].Name));
        Assert.Equal(Section.Screens, desk.Studio.Section);
        Assert.DoesNotContain(Validator.Check(p), d => d.Severity == Severity.Error);
        Shots.Save(window, $"port-added-{look}");
        desk.Shot($"port-main-{look}");
        // One step back takes all of it out again.
        desk.Studio.Session!.Undo();
        Assert.DoesNotContain("moonrise", desk.Studio.Project.Rooms.Keys);
    }

    [AvaloniaFact]
    public async Task Part_of_a_screenshot_becomes_a_sprite_and_a_second_one_shares_tiles()
    {
        var (desk, window, tool) = await OpenAsync();
        await using var _ = desk;
        tool.Load("Moonrise.png", Screenshot());
        await ReadyAsync(desk, tool);

        // As a room, in a new set, and then again into the same set, which has everything already.
        (tool.Use, tool.Size) = (1, 3);
        await ReadyAsync(desk, tool);
        await tool.AddAsync();
        var room = desk.Rooms.Room;
        Assert.Equal((Section.Rooms, "Moonrise", 25, 19), (desk.Studio.Section, room.Name, room.Width, room.Height));
        int tiles = desk.Studio.Project.Tilesets[room.Tileset].Tiles.Length;
        tool.Set = tool.Sets.ToList().IndexOf(room.Tileset);
        await ReadyAsync(desk, tool);
        await tool.AddAsync();
        Assert.Equal((room.Tileset, tiles), (desk.Rooms.Room.Tileset, desk.Studio.Project.Tilesets[room.Tileset].Tiles.Length));
        Assert.Equal("Moonrise 2", desk.Rooms.Room.Name);

        // Drag a frame around the sun, then pull its right edge and nudge it with the keys.
        tool.Use = 3;
        await ReadyAsync(desk, tool);
        var picker = Find<PartPicker>(window, "Picker");
        Point At(double x, double y) => picker.TranslatePoint(picker.PointOf(x, y), window)!.Value;
        void Drag(Point from, Point to) { window.MouseMove(from); window.MouseDown(from, MouseButton.Left); window.MouseMove(to); window.MouseUp(to, MouseButton.Left); desk.Settle(); }
        Drag(At(270, 204), At(380, 324));
        Assert.InRange(tool.Part.X, 268, 272);
        Assert.InRange(tool.Part.Width, 106, 114);
        Drag(At(380, 264), At(392, 264));
        Assert.InRange(tool.Part.Width, 118, 126);
        var before = tool.Part;
        window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.None, null);
        window.KeyPress(Key.Down, RawInputModifiers.Shift, PhysicalKey.None, null);
        Assert.Equal(before with { X = before.X + 1, Height = before.Height + 1 }, tool.Part);
        await ReadyAsync(desk, tool);
        Assert.True(tool.CanAdd, tool.Fit + tool.Warning);
        desk.Settle();
        Shots.Save(window, "port-sprite");
        tool.Name = "Sun";
        await tool.AddAsync();
        Assert.Equal((Section.Sprites, "sun"), (desk.Studio.Section, desk.Studio.Art.Id));
        Assert.Single(desk.Studio.Project.Sprites["sun"].Frames);

        // Choices that cannot work say why.
        tool.OneFrame = false;
        tool.FindPixels = false;
        tool.PixelSize = 1;
        tool.WholePictureCommand.Execute(null);
        await ReadyAsync(desk, tool);
        Assert.False(tool.CanAdd);
        Assert.NotEqual("", tool.Warning);
        tool.Load("notes.txt", [1, 2, 3]);
        Assert.True(tool.IsError);
        Assert.DoesNotContain(Validator.Check(desk.Studio.Project), d => d.Severity == Severity.Error);
        window.Close();
        Assert.Null(desk.Window.PortWindow);
    }
}
