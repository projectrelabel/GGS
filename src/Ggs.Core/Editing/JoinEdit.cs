using System.Numerics;

namespace Ggs.Core.Editing;

/// <summary>
/// Walls, hedges and shores that pick their own corners and edges. A group of tiles is the example: what stands beside each
/// tile in it shows where that tile belongs, and the same is looked for around each tile in a room.
/// </summary>
public sealed class Joining
{
    // The eight places round a tile, clockwise from above.
    private static readonly (int X, int Y)[] Round = [(0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1)];
    private const int Sides = 0b01010101;

    private readonly Dictionary<int, (Cell Cell, bool? Solid)> _known = [];
    private readonly HashSet<int> _members = [];

    public Joining(TileGroup example, Tileset set)
    {
        var all = example.Tiles.Select((t, i) => (t.Index, Solid: example.Solid.ElementAtOrDefault(i) ?? set.Tiles[t.Index].Solid)).ToList();
        // What is around the wall in the example is no part of it: open floor round solid tiles, or the tile that erasing leaves.
        bool bySolid = all.Any(t => t.Solid) && all.Any(t => !t.Solid), byBlank = !bySolid && all.Any(t => t.Index == 0) && all.Any(t => t.Index != 0);
        bool Part(int x, int y) => x >= 0 && y >= 0 && x < example.Width && y < example.Height && all[y * example.Width + x] is var t && (bySolid ? t.Solid : !byBlank || t.Index != 0);
        void Learn(Func<int, int, bool> part)
        {
            foreach (var (x, y) in RoomEdit.Cells(new(0, 0, example.Width, example.Height)))
            {
                if (!Part(x, y)) continue;
                int i = y * example.Width + x;
                _members.Add(example.Tiles[i].Index);
                _known.TryAdd(Shape(part, x, y), (example.Tiles[i], example.Solid.ElementAtOrDefault(i)));
            }
        }
        Learn(Part);
        // Walls all round a room show what it looks like when the wall goes on outside. What was learned first counts.
        if (bySolid || byBlank) Learn((x, y) => x < 0 || y < 0 || x >= example.Width || y >= example.Height || Part(x, y));
    }

    /// <summary>Three by three tiles show every edge and corner. Less than that cannot.</summary>
    public static bool CanShow(int width, int height) => width >= 3 && height >= 3;
    public bool IsPart(Cell cell) => _members.Contains(cell.Index);
    public bool IsEmpty => _known.Count == 0;
    /// <summary>What one alone looks like.</summary>
    public Cell Alone => Pick(0).Cell;

    /// <summary>One bit for each place round a tile that has the wall too. A corner only matters between two sides that have it.</summary>
    private static int Shape(Func<int, int, bool> part, int x, int y)
    {
        int shape = 0;
        for (int i = 0; i < 8; i++) if (part(x + Round[i].X, y + Round[i].Y)) shape |= 1 << i;
        for (int i = 1; i < 8; i += 2) if ((shape >> (i - 1) & 1) == 0 || (shape >> ((i + 1) % 8) & 1) == 0) shape &= ~(1 << i);
        return shape;
    }

    private static int Mirrored(int shape)
    {
        int other = 0;
        for (int i = 0; i < 8; i++) if ((shape >> i & 1) != 0) other |= 1 << (8 - i) % 8;
        return other;
    }

    private (Cell Cell, bool? Solid) Pick(int shape)
    {
        if (_known.TryGetValue(shape, out var exact)) return exact;
        // The same the other way round, and then whatever is most like it: first by its sides, then by its corners.
        if (_known.TryGetValue(Mirrored(shape), out var other)) return (other.Cell with { FlipX = !other.Cell.FlipX }, other.Solid);
        return _known.OrderBy(k => 10 * BitOperations.PopCount((uint)((k.Key ^ shape) & Sides)) + BitOperations.PopCount((uint)((k.Key ^ shape) & ~Sides))).ThenByDescending(k => k.Key & shape).First().Value;
    }

    /// <summary>Puts the wall on some cells, and makes it and what it touches fit together.</summary>
    public Room Paint(Room room, IEnumerable<(int X, int Y)> cells)
    {
        var wanted = cells.Where(c => Inside(room, c)).ToHashSet();
        return wanted.Count == 0 || IsEmpty ? room : Fit(room, wanted, wanted);
    }

    /// <summary>After tiles were changed by something else: closes the wall where a part of it was taken away.</summary>
    public Room Mend(Room before, Room after)
    {
        if (IsEmpty || before.Tiles == after.Tiles || before.Width != after.Width || before.Height != after.Height) return after;
        var gone = RoomEdit.Cells(new(0, 0, after.Width, after.Height)).Where(c => IsPart(before[c.X, c.Y]) && !IsPart(after[c.X, c.Y])).ToHashSet();
        return gone.Count == 0 ? after : Fit(after, [], gone);
    }

    private Room Fit(Room room, HashSet<(int X, int Y)> added, HashSet<(int X, int Y)> changed)
    {
        // The wall goes on beyond the edge of the room.
        bool Part(int x, int y) => !Inside(room, (x, y)) || added.Contains((x, y)) || IsPart(room[x, y]);
        var tiles = room.Tiles.ToBuilder();
        var solid = new List<((int X, int Y) At, bool? Solid)>();
        foreach (var c in changed.Concat(changed.SelectMany(c => Round.Select(r => (X: c.X + r.X, Y: c.Y + r.Y)))).Distinct().Where(c => Inside(room, c) && Part(c.X, c.Y)))
        {
            var (cell, blocked) = Pick(Shape(Part, c.X, c.Y));
            tiles[c.Y * room.Width + c.X] = cell;
            solid.Add((c, blocked));
        }
        var next = room with { Tiles = tiles.MoveToImmutable() };
        if (next.Tiles.SequenceEqual(room.Tiles)) next = room;
        foreach (var group in solid.GroupBy(s => s.Solid)) next = RoomEdit.SetSolid(next, group.Select(s => s.At), group.Key);
        return next;
    }

    private static bool Inside(Room room, (int X, int Y) c) => c.X >= 0 && c.Y >= 0 && c.X < room.Width && c.Y < room.Height;
}
