namespace Ggs.Core.Editing;

/// <summary>Where the player can get to with one jump, for the editor. It moves as the engine does in rooms seen from the side: see engine/ggs_side.c.</summary>
public sealed class Jumps
{
    private const int Gravity = 4, MostFall = 64, ShortJump = 24, Head = 2, Left = 3, Right = 12, Size = 16;
    private readonly Room _room;
    private readonly byte[] _hold; // 1 for a wall, 2 for a ledge
    private readonly List<(int X, int Y)> _solids;
    private readonly int _speed;
    private readonly WalkSpeed _walk;

    public Jumps(Project project, Room room)
    {
        var set = project.Tilesets[room.Tileset];
        _room = room;
        _hold = new byte[room.Width * room.Height];
        for (int y = 0; y < room.Height; y++)
            for (int x = 0; x < room.Width; x++) _hold[y * room.Width + x] = room.IsSolid(x, y, set) ? (byte)1 : room.IsLedge(x, y, set) ? (byte)2 : (byte)0;
        // What moves is elsewhere by the time of the jump, so only what stands still counts.
        _solids = [.. room.Objects.Where(o => project.Objects.TryGetValue(o.Kind, out var k) && k.Solid && k.Moves == Movement.None).Select(o => (o.X * 8, o.Y * 8))];
        _speed = PlayerJump.Speed(project.Jump.Height);
        _walk = project.Settings.Player.Speed;
    }

    /// <summary>Everywhere the player is, in pixels, one place for each frame, and whether the last one is on the ground.</summary>
    public sealed record Flight(IReadOnlyList<(int X, int Y)> Places, bool Lands);

    /// <param name="Across">As far as it goes to the left and to the right, with the button held down.</param>
    /// <param name="Up">Straight up.</param>
    /// <param name="Landings">Every place that the player can land on, by walking for a shorter time or letting go early too.</param>
    public sealed record Reach((int X, int Y) From, Flight Across, Flight Back, Flight Up, IReadOnlyList<(int X, int Y)> Landings)
    {
        /// <summary>How high the feet get, in tiles.</summary>
        public int High => Math.Max(0, (From.Y - Up.Places.Min(p => p.Y)) / 8);
        private int Far(Flight f) => f.Lands ? Math.Abs(f.Places[^1].X - From.X) / 8 : 0;
        /// <summary>How many tiles further on the player lands at the most.</summary>
        public int FarRight => Far(Across);
        public int FarLeft => Far(Back);
    }

    private int Hold(int x, int y) => _hold[(y >> 3) * _room.Width + Math.Min(x >> 3, _room.Width - 1)];
    private int Width => _room.Width * 8;
    private int Height => _room.Height * 8;
    private bool Solid(int x, int y) => (Hold(x, y) & 1) != 0;
    private int Row(int x, int y) => y >= Height ? 0 : Hold(x + Left, y) | Hold(x + 8, y) | Hold(x + Right, y);
    private static bool Near(int a, int b, int low, int high) => a - b >= -low && a - b < high;

    private int TopBetween(int x, int from, int far) => _solids.Where(o => o.Y - from >= 0 && o.Y - from <= far && Near(x, o.X, 12, 13)).Select(o => o.Y).DefaultIfEmpty(int.MaxValue).Min();
    private bool Stands(int x, int y) => (y + Size & 7) == 0 && Row(x, y + Size) != 0 || TopBetween(x, y + Size, 0) != int.MaxValue;
    private bool Blocked(int x, int y, int way)
    {
        int edge = way < 0 ? x + Left : x + Right;
        return Solid(edge, y + Head) || Solid(edge, y + 9) || Solid(edge, y + 15) || _solids.Any(o => Near(x, o.X, 12, 13) && Near(y, o.Y, 15, 14));
    }

    /// <summary>Where the player stands when the feet are over a tile, or null if there is no floor there.</summary>
    public (int X, int Y)? Stand(int column, int row)
    {
        if (!_room.Side || column < 0 || row < 0 || column >= _room.Width || row >= _room.Height) return null;
        int x = Math.Clamp(column * 8 - 4, 0, Width - Size);
        while (row >= 0 && (_hold[row * _room.Width + column] & 1) != 0) row--; // in a wall: on top of it
        for (int y = Math.Max(0, row * 8 - 8); y + Size < Height; y++)
            if (Stands(x, y)) return Solid(x + Left, y + 15) || Solid(x + Right, y + 15) ? null : (x, y);
        return null;
    }

    /// <param name="way">-1 for the left, 1 for the right, or 0.</param>
    /// <param name="walks">For how many frames the player keeps walking.</param>
    /// <param name="holds">For how many the button is held down.</param>
    public Flight Fly((int X, int Y) from, int way, int walks, int holds)
    {
        var (x, y) = from;
        int fall = -_speed, part = 0;
        var places = new List<(int, int)> { from };
        for (int frame = 0; frame < 600; frame++)
        {
            if (way != 0 && frame < walks)
                for (int far = _walk switch { WalkSpeed.Slow => (frame & 3) != 0 ? 1 : 0, WalkSpeed.Quick => (frame & 1) + 1, WalkSpeed.Fast => 2, _ => 1 }; far > 0; far--)
                    if (x + way >= 0 && x + way <= Width - Size && !Blocked(x + way, y, way)) x += way;
            if (frame > 0 && fall >= 0 && Stands(x, y)) { places.Add((x, y)); return new(places, true); }
            if (fall < 0)
            {
                if (frame >= holds && fall < -ShortJump) fall = -ShortJump;
                part -= fall;
                int far = part >> 4;
                part &= 15;
                if (far > 0) y = Rise(x, y, far, ref fall);
            }
            else
            {
                part += fall;
                int far = part >> 4;
                part &= 15;
                if (far > 0)
                {
                    int top = TopBetween(x, y + Size, far), row = y + 15 + far & ~7;
                    if (row != (y + 15 & ~7) && row < top && Row(x, row) != 0) top = row;
                    if (top != int.MaxValue) { y = top - Size; fall = part = 0; }
                    else if ((y += far) + Size >= Height) { places.Add((x, Height - Size)); return new(places, false); }
                }
            }
            if (fall < MostFall) fall += Gravity;
            places.Add((x, y));
        }
        return new(places, false);
    }

    private int Rise(int x, int y, int far, ref int fall)
    {
        if (far > y) { far = y; fall = 0; }
        int to = y - far;
        if (to + Head >> 3 != y + Head >> 3 && (Row(x, to + Head) & 1) != 0) { to = ((to + Head >> 3) + 1 << 3) - Head; fall = 0; }
        foreach (var o in _solids)
            if (y + Head - Size - o.Y is var gap && gap >= 0 && gap < y - to && Near(x, o.X, 12, 13)) { to = o.Y + Size - Head; fall = 0; }
        return to;
    }

    public Reach? From(int column, int row)
    {
        if (Stand(column, row) is not { } start) return null;
        const int always = 999;
        Flight across = Fly(start, 1, always, always), back = Fly(start, -1, always, always);
        var landings = new HashSet<(int X, int Y)>();
        foreach (int holds in new[] { 1, 6, always })
            foreach (var (way, most) in new[] { (1, across), (-1, back) })
                for (int walks = most.Places.Count; walks >= 0; walks -= 2)
                    if (Fly(start, way, walks, holds) is { Lands: true } f) landings.Add(f.Places[^1]);
        return new(start, across, back, Fly(start, 0, 0, always), [.. landings.OrderBy(l => l.X).ThenBy(l => l.Y)]);
    }
}
