using System.Collections.Immutable;
using Ggs.Core;

namespace Ggs.Compiler;

/// <summary>
/// Puts the decorations of the screens into the game. The console can only show finished tiles, so
/// each decorated screen gets a room of its own, with the room behind it, the frame and the
/// ornaments drawn into one picture. The build, the budget and the preview all use these rooms.
/// </summary>
public static class ScreenStage
{
    /// <summary>No room that a person makes can have such an id.</summary>
    public static bool IsStage(string id) => id.StartsWith('~');
    /// <summary>The room that a decorated screen is drawn over, or null for a plain colour.</summary>
    internal static string? Behind(Project staged, string id) => staged.Rooms[id].Name is { Length: > 0 } room ? room : null;
    /// <summary>What problems call the screen that this was made for.</summary>
    internal static string NameOf(Project project, string id) => Screen.All(project).First(s => s.Key == id) is var s && s.Kind is { } kind ? Screen.Name(kind) : Screen.CardName(s.Screen);

    public static Project Set(Project project, Target target)
    {
        foreach (var (key, kind, screen) in Screen.All(project))
            if (ScreenLook.IsDecorated(screen)) project = Set(project, key, kind, screen, target);
        return project;
    }

    /// <summary>How many of the background tiles the screen takes up, of the 256 that there are.</summary>
    public static int Tiles(Project project, string key, Target target)
    {
        project = Set(project, target);
        var screen = Screen.All(project).First(s => s.Key == key).Screen;
        string tileset = project.Rooms[screen.Room ?? project.Settings.Player.Room].Tileset;
        var pool = new TilePool(matchFlips: true);
        pool.Add([.. new byte[64]]);
        foreach (int i in project.Rooms.Values.Where(r => r.Tileset == tileset).SelectMany(r => r.Tiles).Select(c => c.Index).Distinct()) pool.Add(project.Tilesets[tileset].Tiles[i].Pixels);
        return pool.Tiles.Count + GameData.LettersFor(project).Length + screen.LargeLetters.Count() * 4;
    }

    /// <summary>The colours in use, with those that were left to GGS filled in.</summary>
    public static (string Palette, int Paper, int Ink, int Line) Colours(Project project, Screen screen)
    {
        var room = project.Rooms[screen.Room ?? project.Settings.Player.Room];
        string palette = screen.Room is null && screen.Look.Palette is { } own ? own : project.Tilesets[room.Tileset].Palette;
        var colours = project.Palettes[palette];
        var (dark, light) = GameData.Ink(colours);
        var look = screen.Look;
        int Brightness(int i) => colours.GameGear[i].R * 3 + colours.GameGear[i].G * 6 + colours.GameGear[i].B;
        int Against(int other) => Math.Abs(Brightness(dark) - Brightness(other)) > Math.Abs(Brightness(light) - Brightness(other)) ? dark : light;
        int paper = look.Paper ?? (look.Ink is { } i ? Against(i) : dark), ink = look.Ink ?? Against(paper);
        return (palette, paper, ink, look.Line ?? ink);
    }

    /// <summary>A screen shows one picture, so of a long level it takes the beginning.</summary>
    internal static Room Beginning(Room room) => !room.IsLong ? room : Ggs.Core.Editing.RoomEdit.Resize(room, HardwareProfile.MapColumns, room.Height) is var start ? start with
    {
        Objects = [.. room.Objects.Where(o => o.X + 2 <= start.Width && o.Path.All(p => p.X + 2 <= start.Width)).Take(Validator.ObjectsPerRoom)],
        Triggers = [.. room.Triggers.Where(t => t.X + t.Width <= start.Width)],
    } : room;

    private static Project Set(Project project, string key, ScreenKind? kind, Screen screen, Target target)
    {
        var (wide, high) = ScreenPicture.Size(target);
        wide /= 8;
        high /= 8;
        var behind = screen.Room is { } id ? Beginning(project.Rooms[id]) : null;
        var (paletteId, paper, ink, line) = Colours(project, screen);
        var palette = project.Palettes[paletteId];
        int width = Math.Max(wide, behind?.Width ?? 0), height = Math.Max(high, behind?.Height ?? 0);
        // Where the engine puts a room that is smaller than the picture.
        int left = behind is null ? 0 : Math.Max(0, wide - behind.Width) / 2, top = behind is null ? 0 : Math.Max(0, high - behind.Height) / 2;
        var canvas = new Canvas(width, height);
        if (behind is null) canvas.Fill(0, 0, wide, high, paper, front: false);
        else
        {
            var set = project.Tilesets[behind.Tileset];
            for (int y = 0; y < behind.Height; y++)
                for (int x = 0; x < behind.Width; x++)
                    canvas.Put([.. TileConverter.Flip(set.Tiles[behind[x, y].Index].Pixels, 8, behind[x, y].FlipX, behind[x, y].FlipY)], (left + x) * 8, (top + y) * 8);
        }

        var layout = screen.Layout(kind);
        int middle = wide / 2, down = target == Target.GameGear ? 0 : 3;
        bool written = behind is not null && !screen.Look.Box; // the words become part of the picture
        if (behind is not null && PanelWidth(screen, kind) is > 0 and var panel)
        {
            int from = written ? layout.Choices - 1 : layout.PanelTop, to = written && screen.Entries.IsEmpty ? from : layout.PanelEnd;
            panel = Math.Min(panel + panel % 2, wide);
            for (int y = from; y < to; y++) canvas.Fill(middle - panel / 2, y + down, panel, 1, paper, front: true);
        }
        ScreenArt.DrawFrame(screen.Look.Frame, canvas, wide, high, line, ScreenArt.Between(palette, line, paper), paper);
        foreach (var o in screen.Look.Ornaments)
        {
            var (x, y) = Ornament.On(target, o.X, o.Y);
            var (pixels, w) = ScreenArt.Draw(project, o, palette);
            canvas.Draw(pixels, w, x * 8, y * 8, wide, high);
        }
        if (written)
        {
            var heading = screen.HeadingText.Take(Screen.HeadingLines).ToList();
            var words = screen.WordsText.Take(screen.MostWords(kind)).ToList();
            foreach (bool edge in new[] { true, false })
            {
                for (int i = 0; i < heading.Count; i++) Write(heading[i], middle - heading[i].Length, layout.Heading + i * 2, 2, edge);
                for (int i = 0; i < words.Count; i++) Write(words[i], middle - (words[i].Length + 1) / 2, layout.Words + i, 1, edge);
            }
        }

        var (tiles, cells) = canvas.ToTiles();
        var solid = ImmutableArray.CreateBuilder<bool?>(width * height);
        for (int i = 0; i < width * height; i++)
            solid.Add(behind is not null && (i % width - left, i / width - top) is var (x, y) && (x < 0 || y < 0 || x >= behind.Width || y >= behind.Height || behind.IsSolid(x, y, project.Tilesets[behind.Tileset])));
        var stage = new Room
        {
            // The name says which room is behind it.
            Name = screen.Room ?? "", Tileset = key, Width = width, Height = height, Tiles = cells, Solid = solid.ToImmutable(), Front = [.. canvas.Front],
            // All objects stay, in the same order, because the game remembers which ones were taken by their number.
            Objects = behind is null ? [] : [.. behind.Objects.Select(o => o with { X = o.X + left, Y = o.Y + top, Path = [.. o.Path.Select(p => new MapPosition(p.X + left, p.Y + top))] })],
            Exits = behind is null ? [] : [.. behind.Exits.Select(e => e with { X = e.X + left, Y = e.Y + top })],
        };
        var next = screen with { Room = key, Staging = behind is null ? ScreenStaging.Plain : ScreenStaging.Room };
        if (written) next = next with { Heading = "", Words = "", Look = next.Look with { Box = true } };
        project = project with
        {
            Tilesets = project.Tilesets.SetItem(key, new("", paletteId, 16, tiles) { Ink = (paper, ink) }),
            Rooms = project.Rooms.SetItem(key, stage),
        };
        // The rows were worked out with all of the words, so entries stay where they are without them.
        if (written && !screen.Entries.IsEmpty) next = next with { ChoiceAt = layout.Choices };
        return kind is { } known ? project with { Screens = project.Screens.SetItem(known, next) } : project with { Cards = project.Cards.SetItem(key[3..], next) };

        void Write(string text, int column, int row, int size, bool edge)
        {
            for (int n = 0; n < text.Length; n++)
                for (int i = 0; i < 64 * size * size; i++)
                {
                    int x = i % (8 * size), y = i / (8 * size);
                    if (!ScreenPicture.Dot(text[n], x / size, y / size)) continue;
                    int px = (column + n * size) * 8 + x, py = (row + down) * 8 + y;
                    if (!edge) canvas.Set(px, py, ink);
                    else for (int d = 0; d < 9; d++) canvas.Set(px + d % 3 - 1, py + d / 3 - 1, paper);
                }
        }
    }

    /// <summary>The block behind the heading, the words and the entries, in tiles. 0 if there are none.</summary>
    internal static int PanelWidth(Screen screen, ScreenKind? kind)
    {
        int widest = screen.HeadingText.Take(Screen.HeadingLines).Select(l => l.Length * 2).Concat(screen.WordsText.Take(screen.MostWords(kind)).Select(l => l.Length)).Append(screen.Entries.IsEmpty ? 0 : screen.EntryWidth + 2).Max();
        return widest == 0 ? 0 : widest + 2;
    }

    /// <summary>A picture made of palette entries, which remembers where something was drawn over the room.</summary>
    internal sealed class Canvas(int width, int height)
    {
        private readonly byte[] _pixels = new byte[width * height * 64];
        public readonly bool[] Front = new bool[width * height];

        public void Set(int x, int y, int colour)
        {
            if (x < 0 || y < 0 || x >= width * 8 || y >= height * 8) return;
            _pixels[y * width * 8 + x] = (byte)colour;
            Front[y / 8 * width + x / 8] = true;
        }
        public void Put(ReadOnlySpan<byte> tile, int left, int top) { for (int i = 0; i < 64; i++) _pixels[(top + i / 8) * width * 8 + left + i % 8] = tile[i]; }
        public void Fill(int x, int y, int w, int h, int colour, bool front)
        {
            for (int row = y * 8; row < Math.Min(y + h, height) * 8; row++) Array.Fill(_pixels, (byte)colour, row * width * 8 + x * 8, w * 8);
            if (front) for (int row = y; row < Math.Min(y + h, height); row++) Array.Fill(Front, true, row * width + x, w);
        }
        /// <param name="pixels">Entries of the palette, or -1 where it is see-through.</param>
        public void Draw(int[] pixels, int w, int left, int top, int wide, int high)
        {
            for (int i = 0; i < pixels.Length; i++)
                if (pixels[i] >= 0 && left + i % w < wide * 8 && top + i / w < high * 8) Set(left + i % w, top + i / w, pixels[i]);
        }

        public (ImmutableArray<Tile> Tiles, ImmutableArray<Cell> Cells) ToTiles()
        {
            var pool = new TilePool(matchFlips: true);
            var cells = ImmutableArray.CreateBuilder<Cell>(width * height);
            for (int i = 0; i < width * height; i++)
            {
                var tile = new byte[64];
                for (int row = 0; row < 8; row++) Array.Copy(_pixels, (i / width * 8 + row) * width * 8 + i % width * 8, tile, row * 8, 8);
                cells.Add(pool.Add([.. tile]));
            }
            return ([.. pool.Tiles.Select(t => new Tile(null, false, t))], cells.ToImmutable());
        }
    }
}
