namespace Ggs.Core;

/// <summary>Draws tiles, sprites and rooms exactly as the console shows them, as BGRA pixels.</summary>
public static class Picture
{
    public static uint[] Colours(Palette palette, Target target) =>
        [.. palette.For(target).Select(c => 0xFF000000u | (uint)c.R << 16 | (uint)c.G << 8 | c.B)];

    public static void DrawTile(ReadOnlySpan<byte> pixels, Cell cell, uint[] colours, Span<uint> target, int stride, int left, int top)
    {
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
                target[(top + y) * stride + left + x] = colours[pixels[(cell.FlipY ? 7 - y : y) * 8 + (cell.FlipX ? 7 - x : x)]];
    }

    public static uint[] DrawRoom(Project project, Room room, Target target)
    {
        var set = project.Tilesets[room.Tileset];
        var colours = Colours(project.Palettes[set.Palette], target);
        int stride = room.Width * 8;
        var pixels = new uint[stride * room.Height * 8];
        for (int y = 0; y < room.Height; y++)
            for (int x = 0; x < room.Width; x++) DrawTile(set.Tiles[room[x, y].Index].Pixels.AsSpan(), room[x, y], colours, pixels, stride, x * 8, y * 8);
        return pixels;
    }

    /// <summary>Entry 0 is see-through, as it is on the console.</summary>
    public static uint[] DrawFrame(Project project, Sprite sprite, Cell cell, Target target)
    {
        var colours = Colours(project.Palettes[sprite.Palette], target);
        var pixels = TileConverter.Flip(sprite.Frames[cell.Index], sprite.FrameWidth, cell.FlipX, cell.FlipY);
        return [.. pixels.Select(p => p == 0 ? 0u : colours[p])];
    }
}
