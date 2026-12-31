using System.Globalization;
using System.Text.RegularExpressions;
using Ggs.Core;

namespace Ggs.Compiler;

/// <summary>Draws the title, game over and ending, and the counts during play, as the console shows them. The tests compare these with the emulator.</summary>
public static partial class ScreenPicture
{
    private static readonly Lazy<byte[]> Font = new(() =>
    {
        // The letters come from the same file that is built into every game.
        string source = File.ReadAllText(Path.Combine(SupportLibrary.SourceFolder, "devkitSMS", "SMSlib", "SMSlib_autotext.c"));
        return [.. HexByte().Matches(source[source.IndexOf("1bpp[768]", StringComparison.Ordinal)..]).Take(768).Select(m => byte.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture))];
    });
    [GeneratedRegex("0x([0-9a-fA-F]{2})")] private static partial Regex HexByte();

    public static (int Width, int Height) Size(Target target) => target == Target.GameGear ? (160, 144) : (256, 192);

    /// <summary>Whether a letter has a dot here.</summary>
    internal static bool Dot(char c, int x, int y) => (Font.Value[((c is < ' ' or > '~' ? '?' : c) - 32) * 8 + y] >> (7 - x) & 1) == 1;

    /// <summary>One screen, over its room or a plain colour, as BGRA pixels.</summary>
    /// <param name="saved">Whether to draw the title as it is once there is a saved game to continue.</param>
    public static uint[] Draw(Project project, ScreenKind kind, Target target, bool saved) => Draw(project, Screen.All(project).First(s => s.Kind == kind).Key, target, saved);

    /// <param name="key">As <see cref="Screen.All"/> has it.</param>
    public static uint[] Draw(Project project, string key, Target target, bool saved)
    {
        project = ScreenStage.Set(project, target);
        var (_, kind, screen) = Screen.All(project).First(s => s.Key == key);
        var room = project.Rooms[screen.Room ?? project.Settings.Player.Room];
        var colours = Picture.Colours(project.Palettes[project.Tilesets[room.Tileset].Palette], target);
        var ink = GameData.Ink(project, room.Tileset);
        var (w, h) = Size(target);
        uint dark = colours[ink.Dark], light = colours[ink.Light];
        uint[] pixels;
        if (screen.Room is null) Array.Fill(pixels = new uint[w * h], dark);
        else pixels = DrawRoom(project, room, target);

        int middle = w / 16, top = target == Target.GameGear ? 0 : 3;
        // More than fits is reported as a problem; here it is only left out.
        var layout = screen.Layout(kind);
        var heading = screen.HeadingText.Take(Screen.HeadingLines).ToList();
        var words = screen.WordsText.Take(screen.MostWords(kind)).ToList();
        if (screen.Staging == ScreenStaging.None && ScreenStage.PanelWidth(screen, kind) is > 0 and var panel) Panel(layout.PanelTop, layout.PanelEnd, panel);
        for (int i = 0; i < heading.Count; i++)
            for (int n = 0; n < heading[i].Length; n++) Letter(heading[i][n], middle - heading[i].Length + n * 2, layout.Heading + i * 2, 2);
        for (int i = 0; i < words.Count; i++) Line(words[i], middle - (words[i].Length + 1) / 2, layout.Words + i);

        if (!screen.Entries.IsEmpty)
        {
            byte Now(string? variable) => project.Variables.FirstOrDefault(v => v.Name == variable)?.Start ?? 0;
            bool Shut(ScreenEntry e) => e.Needs is not null && Now(e.Needs) == 0;
            var open = screen.Entries.Where(e => !Shut(e)).ToList();
            var first = open.FirstOrDefault(e => e.Done is null || Now(e.Done) == 0) ?? open.FirstOrDefault();
            int at = middle - (screen.EntryWidth + 3) / 2, row = layout.Choices;
            foreach (var e in screen.Entries.Take(ScreenEntry.Most))
                Line((ReferenceEquals(e, first) ? ">" : " ") + (e.Done is not null && Now(e.Done) > 0 ? "*" : " ") + screen.EntryText(e, Shut(e)), at, row++);
        }

        var choices = kind is ScreenKind.Title or ScreenKind.GameOver ? screen.Choices.ToList() : [];
        int chosen = 0;
        if (kind == ScreenKind.Title && choices.Count == 2) { if (saved) chosen = 1; else choices.RemoveAt(1); }
        if (choices.Count == 0) return pixels;
        int width = choices.Max(c => c.Length), column = middle + 1 - (width + 1) / 2;
        if (screen.Staging != ScreenStaging.Plain) Panel(Screen.ChoiceRow - 1, Screen.ChoiceRow + choices.Count * 2, width + 6);
        for (int i = 0; i < choices.Count; i++)
        {
            Letter(i == chosen ? '>' : ' ', column - 2, Screen.ChoiceRow + i * 2, 1);
            Line(choices[i], column, Screen.ChoiceRow + i * 2);
        }
        return pixels;

        void Panel(int row, int to, int wide)
        {
            wide = Math.Min(wide + wide % 2, w / 8);
            for (int y = (row + top) * 8; y < Math.Min((to + top) * 8, h); y++) Array.Fill(pixels, dark, y * w + (middle - wide / 2) * 8, wide * 8);
        }
        void Line(string text, int at, int row) { for (int n = 0; n < text.Length; n++) Letter(text[n], at + n, row, 1); }
        void Letter(char c, int at, int row, int size)
        {
            for (int y = 0; y < 8 * size; y++)
                for (int x = 0; x < 8 * size; x++)
                {
                    int px = at * 8 + x, py = (row + top) * 8 + y;
                    if (px >= 0 && px < w && py < h) pixels[py * w + px] = Dot(c, x / size, y / size) ? light : dark;
                }
        }
    }

    /// <summary>The start of the game, with the player's counts in the corners.</summary>
    public static uint[] DrawPlay(Project project, Target target)
    {
        var start = project.Settings.Player;
        var pixels = DrawRoom(project, project.Rooms[start.Room], target);
        var (w, _) = Size(target);
        var palette = project.Palettes[project.Sprites[start.Sprite].Palette];
        var colours = Picture.Colours(palette, target);
        var player = project.Sprites[start.Sprite];
        var room = project.Rooms[start.Room];
        if (player.Animations.GetValueOrDefault("down") is { IsDefaultOrEmpty: false } down) DrawSprite(pixels, target, room, Picture.DrawFrame(project, player, down[0], target), player.FrameWidth, start.X * 8, start.Y * 8 + 16 - player.FrameHeight);
        for (int i = 0; i < project.Hud.Length && i < HudItem.Most; i++)
        {
            int Value(int n) => Math.Min(99, n < project.Hud.Length ? project.Variables.FirstOrDefault(v => v.Name == project.Hud[n].Variable)?.Start ?? 0 : 0);
            int column = i / 2, value = Value(i); // the first two go one above the other on the left
            bool wide = Value(column * 2) > 9 || Value(column * 2 + 1) > 9;
            int x = column == 0 ? 4 : w - 20 - (wide ? 8 : 0), y = 4 + i % 2 * 8;
            Put(HudArt.Icon(project.Hud[i].Icon, palette), x, y);
            Put(HudArt.Digit(value > 9 ? value / 10 : value, palette), x + 8, y);
            if (value > 9) Put(HudArt.Digit(value % 10, palette), x + 16, y);
        }
        return pixels;

        void Put(byte[] tile, int x, int y)
        {
            for (int i = 0; i < 64; i++) if (tile[i] != 0) pixels[(y + i / 8) * w + x + i % 8] = colours[tile[i]];
        }
    }

    /// <summary>A page of words over a room, as they are once they have all appeared.</summary>
    /// <param name="page">From 0. The answers belong to the last page.</param>
    public static uint[] DrawWords(Project project, string roomId, Target target, string who, string words, int page, IReadOnlyList<string> answers)
    {
        var room = project.Rooms[roomId];
        var pixels = DrawRoom(project, room, target);
        var (w, h) = Size(target);
        var colours = Picture.Colours(project.Palettes[project.Tilesets[room.Tileset].Palette], target);
        var ink = GameData.Ink(project, room.Tileset);
        uint dark = colours[ink.Dark], light = colours[ink.Light];
        int left = w / 16 - Dialogue.Width / 2, top = h / 8 - Dialogue.Height;
        var speaker = project.Speakers.GetValueOrDefault(who);
        var portrait = speaker?.Sprite is { } id ? project.Sprites.GetValueOrDefault(id) : null;
        Block(0, 0, Dialogue.Width, Dialogue.Height);
        if (speaker is not null)
        {
            string name = speaker.Name[..Math.Min(speaker.Name.Length, Speaker.LongestName)];
            Block(0, -1, name.Length + 2, 1);
            Line(name, 1, -1);
        }
        if (portrait is { FrameWidth: 16, FrameHeight: 16 })
        {
            var art = Picture.DrawFrame(project, portrait, Still(portrait), target);
            uint behind = Picture.Colours(project.Palettes[project.Sprites[project.Settings.Player.Sprite].Palette], target)[GameData.BehindPortrait(project, room.Tileset, target)];
            for (int i = 0; i < 256; i++) pixels[((top + 1) * 8 + i / 16) * w + (left + 1) * 8 + i % 16] = art[i] == 0 ? behind : art[i];
        }
        var pages = Dialogue.Pages(words, portrait is not null);
        var lines = pages[Math.Clamp(page, 0, pages.Length - 1)];
        for (int i = 0; i < lines.Length; i++) Line(lines[i], Dialogue.Width - 1 - Dialogue.LineLength(portrait is not null), 1 + i);
        if (answers.Count > 0 && page >= pages.Length - 1)
        {
            int width = Math.Min(Dialogue.LongestAnswer, answers.Max(a => a.Length)), column = Dialogue.Width - 3 - width, row = -3 - answers.Count;
            Block(column, row, width + 3, answers.Count + 2);
            Line(">", column + 1, row + 1);
            for (int i = 0; i < answers.Count; i++) Line(answers[i][..Math.Min(answers[i].Length, width)], column + 2, row + 1 + i);
        }
        return pixels;

        void Block(int column, int row, int wide, int high)
        {
            for (int y = (top + row) * 8; y < (top + row + high) * 8; y++) Array.Fill(pixels, dark, y * w + (left + column) * 8, wide * 8);
        }
        void Line(string text, int column, int row)
        {
            for (int n = 0; n < text.Length; n++)
                for (int i = 0; i < 64; i++) pixels[((top + row) * 8 + i / 8) * w + (left + column + n) * 8 + i % 8] = Dot(text[n], i % 8, i / 8) ? light : dark;
        }
    }

    private static uint[] DrawRoom(Project project, Room room, Target target)
    {
        var (w, h) = Size(target);
        var pixels = new uint[w * h];
        Array.Fill(pixels, 0xFF000000u);
        var from = Picture.DrawRoom(project, room, target);
        int rw = room.Width * 8, rh = room.Height * 8, left = rw < w ? (w - rw) / 2 & ~7 : 0, top = rh < h ? (h - rh) / 2 & ~7 : 0;
        for (int y = 0; y < Math.Min(rh, h); y++) Array.Copy(from, y * rw, pixels, (y + top) * w + left, Math.Min(rw, w));
        foreach (var o in room.Objects)
        {
            if (!project.Objects.TryGetValue(o.Kind, out var kind) || !project.Sprites.TryGetValue(kind.Sprite, out var sprite)) continue;
            var art = Picture.DrawFrame(project, sprite, Still(sprite), target);
            // Decorations are in front, except where they show entry 0 of the palette.
            if (!room.Front.IsDefaultOrEmpty)
                for (int i = 0; i < art.Length; i++)
                    if ((o.X * 8 + i % sprite.FrameWidth, o.Y * 8 + i / sprite.FrameWidth) is var (x, y) && x < rw && y < rh && room.Front[y / 8 * room.Width + x / 8]
                        && (room[x / 8, y / 8] is var c && project.Tilesets[room.Tileset].Tiles[c.Index].Pixels[(c.FlipY ? 7 - y % 8 : y % 8) * 8 + (c.FlipX ? 7 - x % 8 : x % 8)] != 0)) art[i] = 0;
            DrawSprite(pixels, target, room, art, sprite.FrameWidth, o.X * 8, o.Y * 8);
        }
        return pixels;
    }

    /// <summary>The step that stands for a sprite when it does not move.</summary>
    internal static Cell Still(Sprite sprite) => (sprite.Animations.GetValueOrDefault("idle") is { IsDefaultOrEmpty: false } idle ? idle : sprite.Animations.GetValueOrDefault("down") is { IsDefaultOrEmpty: false } down ? down : [default])[0];

    private static void DrawSprite(uint[] pixels, Target target, Room room, uint[] art, int width, int left, int top)
    {
        var (w, h) = Size(target);
        left += Math.Max(0, (w - room.Width * 8) / 2 & ~7);
        top += Math.Max(0, (h - room.Height * 8) / 2 & ~7);
        for (int i = 0; i < art.Length; i++)
        {
            int x = left + i % width, y = top + i / width;
            if (art[i] != 0 && x >= 0 && y >= 0 && x < w && y < h) pixels[y * w + x] = art[i];
        }
    }
}
