using System.Collections.Immutable;

namespace Ggs.Core.Editing;

/// <summary>A copied block of tiles and collision settings.</summary>
public sealed record Stamp(int Width, int Height, ImmutableArray<Cell> Tiles, ImmutableArray<bool?> Solid);

public readonly record struct Area(int X, int Y, int Width, int Height)
{
    public static Area Between(int x1, int y1, int x2, int y2) => new(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x1 - x2) + 1, Math.Abs(y1 - y2) + 1);
    public bool Contains(int x, int y) => x >= X && y >= Y && x < X + Width && y < Y + Height;
    public Area Within(int width, int height)
    {
        int left = Math.Clamp(X, 0, width), top = Math.Clamp(Y, 0, height);
        return new(left, top, Math.Clamp(X + Width, left, width) - left, Math.Clamp(Y + Height, top, height) - top);
    }
}

/// <summary>Changes to one room. Each returns the same room when there was nothing to change.</summary>
public static class RoomEdit
{
    /// <summary>The cells a brush passes through between two points, so that a fast stroke leaves no gaps.</summary>
    public static IEnumerable<(int X, int Y)> Line(int x1, int y1, int x2, int y2)
    {
        int dx = Math.Abs(x2 - x1), dy = -Math.Abs(y2 - y1), sx = x1 < x2 ? 1 : -1, sy = y1 < y2 ? 1 : -1, error = dx + dy;
        while (true)
        {
            yield return (x1, y1);
            if (x1 == x2 && y1 == y2) yield break;
            int twice = 2 * error;
            if (twice >= dy) { error += dy; x1 += sx; }
            if (twice <= dx) { error += dx; y1 += sy; }
        }
    }

    public static IEnumerable<(int X, int Y)> Cells(Area area)
    {
        for (int y = area.Y; y < area.Y + area.Height; y++)
            for (int x = area.X; x < area.X + area.Width; x++) yield return (x, y);
    }

    public static Room Paint(Room room, IEnumerable<(int X, int Y)> cells, Cell tile)
    {
        ImmutableArray<Cell>.Builder? tiles = null;
        foreach (var (x, y) in cells)
            if (Inside(room, x, y) && (tiles?[y * room.Width + x] ?? room[x, y]) != tile) (tiles ??= room.Tiles.ToBuilder())[y * room.Width + x] = tile;
        return tiles is null ? room : room with { Tiles = tiles.MoveToImmutable() };
    }

    /// <summary>Paints a stamp repeatedly from a fixed corner, so dragging lays a pattern that lines up.</summary>
    public static Room PaintPattern(Room room, IEnumerable<(int X, int Y)> cells, Stamp stamp, int originX, int originY)
    {
        foreach (var group in cells.GroupBy(c => stamp.Tiles[Wrap(c.Y - originY, stamp.Height) * stamp.Width + Wrap(c.X - originX, stamp.Width)]))
            room = Paint(room, group, group.Key);
        return room;
        static int Wrap(int v, int size) => (v % size + size) % size;
    }

    /// <summary>All cells joined to this one, side by side, that hold the same tile.</summary>
    public static List<(int X, int Y)> Connected(Room room, int x, int y)
    {
        var found = new List<(int, int)>();
        if (!Inside(room, x, y)) return found;
        var wanted = room[x, y];
        var seen = new bool[room.Width * room.Height];
        var next = new Stack<(int X, int Y)>([(x, y)]);
        while (next.TryPop(out var c))
        {
            if (!Inside(room, c.X, c.Y) || seen[c.Y * room.Width + c.X] || room[c.X, c.Y] != wanted) continue;
            seen[c.Y * room.Width + c.X] = true;
            found.Add(c);
            next.Push((c.X + 1, c.Y)); next.Push((c.X - 1, c.Y)); next.Push((c.X, c.Y + 1)); next.Push((c.X, c.Y - 1));
        }
        return found;
    }

    public static Room SetSolid(Room room, IEnumerable<(int X, int Y)> cells, bool? solid)
    {
        ImmutableArray<bool?>.Builder? all = null;
        foreach (var (x, y) in cells)
        {
            if (!Inside(room, x, y)) continue;
            int i = y * room.Width + x;
            bool? now = all is not null ? all[i] : room.Solid.IsDefaultOrEmpty ? null : room.Solid[i];
            if (now == solid) continue;
            all ??= (room.Solid.IsDefaultOrEmpty ? [.. new bool?[room.Width * room.Height]] : room.Solid).ToBuilder();
            all[i] = solid;
        }
        return all is null ? room : room with { Solid = all.All(v => v is null) ? [] : all.MoveToImmutable() };
    }

    /// <summary>Blocks or opens cells, storing an exception only where the tile itself says otherwise.</summary>
    public static Room SetBlocked(Room room, Tileset tileset, IEnumerable<(int X, int Y)> cells, bool blocked)
    {
        foreach (var group in cells.Where(c => Inside(room, c.X, c.Y)).ToLookup(c => tileset.Tiles[room[c.X, c.Y].Index].Solid == blocked))
            room = SetSolid(room, group, group.Key ? null : blocked);
        return room;
    }

    public static Stamp Copy(Room room, Area area)
    {
        area = area.Within(room.Width, room.Height);
        return new(area.Width, area.Height, [.. Cells(area).Select(c => room[c.X, c.Y])],
            [.. Cells(area).Select(c => room.Solid.IsDefaultOrEmpty ? null : room.Solid[c.Y * room.Width + c.X])]);
    }

    public static Room Paste(Room room, Stamp stamp, int x, int y)
    {
        foreach (var group in Cells(new(0, 0, stamp.Width, stamp.Height)).GroupBy(c => stamp.Tiles[c.Y * stamp.Width + c.X]))
            room = Paint(room, group.Select(c => (c.X + x, c.Y + y)), group.Key);
        foreach (var group in Cells(new(0, 0, stamp.Width, stamp.Height)).GroupBy(c => stamp.Solid[c.Y * stamp.Width + c.X] switch { null => 0, false => 1, true => 2 }))
            room = SetSolid(room, group.Select(c => (c.X + x, c.Y + y)), group.Key switch { 0 => null, 1 => false, _ => true });
        return room;
    }

    public static Stamp Flip(Stamp s, bool horizontally)
    {
        int From(int x, int y) => horizontally ? y * s.Width + s.Width - 1 - x : (s.Height - 1 - y) * s.Width + x;
        var order = Cells(new(0, 0, s.Width, s.Height)).Select(c => From(c.X, c.Y)).ToArray();
        return s with
        {
            Tiles = [.. order.Select(i => horizontally ? s.Tiles[i] with { FlipX = !s.Tiles[i].FlipX } : s.Tiles[i] with { FlipY = !s.Tiles[i].FlipY })],
            Solid = [.. order.Select(i => s.Solid[i])],
        };
    }

    /// <summary>Keeps the top left corner in place. New cells get the first tile; exits that no longer fit are dropped.</summary>
    public static Room Resize(Room room, int width, int height)
    {
        width = Math.Clamp(width, 4, Room.MostColumns(room.Side));
        height = Math.Clamp(height, 4, HardwareProfile.MapRows);
        if (width == room.Width && height == room.Height) return room;
        var cells = Cells(new(0, 0, width, height)).ToArray();
        return room with
        {
            Width = width, Height = height, Tiles = [.. cells.Select(c => Inside(room, c.X, c.Y) ? room[c.X, c.Y] : default)],
            Solid = room.Solid.IsDefaultOrEmpty ? [] : [.. cells.Select(c => Inside(room, c.X, c.Y) ? room.Solid[c.Y * room.Width + c.X] : null)],
            Exits = [.. room.Exits.Where(e => e.X + e.Width <= width && e.Y + e.Height <= height)],
        };
    }

    private static bool Inside(Room room, int x, int y) => x >= 0 && y >= 0 && x < room.Width && y < room.Height;
}
