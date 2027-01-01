using System.Collections.Immutable;
using Ggs.Core;

namespace Ggs.Compiler;

public enum BudgetLevel { Fine, Close, Over }

/// <param name="Advice">What to do about it, when it is close or over.</param>
public sealed record BudgetLine(string Name, int Used, int Limit, string Text, string? Advice = null)
{
    /// <summary>The room that it is about, or null for the whole game.</summary>
    public string? Room { get; init; }
    public BudgetLevel Level => Used > Limit ? BudgetLevel.Over : Used * 100 >= Limit * 85 ? BudgetLevel.Close : BudgetLevel.Fine;
    public double Share => Limit == 0 ? 0 : Math.Clamp((double)Used / Limit, 0, 1);
}

/// <summary>
/// What the game takes up. Everything drawn or placed is measured by the same conversion the build
/// uses, so it is exact while editing. Only the compiler knows the size of code and work RAM, so
/// those two come from the last build.
/// </summary>
public static class Budget
{
    public static ImmutableArray<BudgetLine> Measure(Project project, Target target, BuildReport? last = null, bool lastIsCurrent = false)
    {
        var data = GameData.Convert(project, target, measureOnly: true);
        var lines = ImmutableArray.CreateBuilder<BudgetLine>();
        void Add(string name, int used, int limit, string text, Func<string> advice, string? room = null)
        {
            var line = new BudgetLine(name, used, limit, text) { Room = room };
            lines.Add(line.Level == BudgetLevel.Fine ? line : line with { Advice = advice() });
        }

        Add("Background tiles", data.BackgroundTiles, HardwareProfile.BackgroundTiles, $"{data.BackgroundTiles} of {HardwareProfile.BackgroundTiles}", () => TileAdvice(project, data));
        Add("Sprite tiles", data.AllSpriteTiles, HardwareProfile.SpriteTiles, $"{data.AllSpriteTiles} of {HardwareProfile.SpriteTiles}", () =>
        {
            string full = data.Sprites.Fullest;
            var used = project.Rooms.GetValueOrDefault(full) is { } room ? room.Objects.Select(o => o.Kind).Distinct().Where(project.Objects.ContainsKey).Select(k => project.Objects[k].Sprite) : [];
            var (id, frames) = used.Append(project.Settings.Player.Sprite).Distinct().Select(s => (s, project.Sprites[s].Animations.Values.SelectMany(a => a).Distinct().Count())).MaxBy(x => x.Item2);
            return $"Only the sprites of one room have to fit at once, and {(project.Rooms.ContainsKey(full) ? GameData.RoomName(project, full) : "a screen")} needs the most. There \"{id}\" has the most frames, {frames}, and each takes 4 tiles. Take out some steps, or move some kinds of object to another room.";
        });

        var (line, where, whereId) = project.Rooms.Select(r => (Sprites: SpritesOnALine(project, r.Value, target, rests: data.Rests, likely: true), Room: r.Value, r.Key)).MaxBy(x => x.Sprites);
        Add("Sprites on a line", line, HardwareProfile.SpritesPerLine, $"{line} of {HardwareProfile.SpritesPerLine}", () => line > HardwareProfile.SpritesPerLine
            ? $"In \"{where.Name}\", {line / 2} things{(project.Hud.Length > 0 ? ", with the counts on screen," : "")} could end up side by side, and only {HardwareProfile.SpritesPerLine / 2} can be drawn at once. The game would take turns, so they would flicker. Take out {(line - HardwareProfile.SpritesPerLine) / 2}, or keep them apart with walls and doors to other rooms."
            : $"\"{where.Name}\" is as full as it can be: one more thing in the same row would make them flicker.", whereId);
        var (sprites, fullest, fullestId) = project.Rooms.Select(x => (r: x.Value, x.Key)).Select(x => (2 * ((x.r.IsLong ? Math.Min(Validator.ObjectsPerRoom, Room.Crowd(x.r).Count) : x.r.Objects.Length) + 1) + GameData.HudTiles(project) / 2, x.r, x.Key)).MaxBy(x => x.Item1);
        Add("Sprites in a room", sprites, HardwareProfile.Sprites, $"{sprites} of {HardwareProfile.Sprites}", () => $"\"{fullest.Name}\" has the most objects. {(fullest.IsLong ? "Move some of them further apart." : "Move some to another room.")}", fullestId);

        // Events and scripts share the banks. How much they take is known from the last build.
        int banks = Math.Max(data.Banks.Banks.Count, BankAllocator.Place(data.Banks, last?.Code ?? []).Values.Select(p => p.Bank - HardwareProfile.FirstDataBank + 1).DefaultIfEmpty(0).Max());
        int rom = 32;
        while (rom < 32 + banks * 16) rom *= 2;
        Add("ROM", 32 + banks * 16, HardwareProfile.MaxRom / 1024, $"{rom} KB", () => "Rooms take the most space. Smaller rooms, or fewer sets of tiles, make the most difference.");
        lines[^1] = lines[^1] with { Text = $"{rom} of {HardwareProfile.MaxRom / 1024} KB" };
        if (last is not null)
        {
            string stale = lastIsCurrent ? "" : ", last build";
            Add("Code", last.CodeUsed, last.CodeLimit, $"{last.CodeUsed * 100.0 / last.CodeLimit:0}%{stale}", () =>
                "This is the engine, with the parts that your game uses, and the lists of what is in each room. Events and scripts are kept elsewhere. Fewer objects and doors help, and so does leaving out something used only once, such as shooting or a walk in an event.");
            Add("Work RAM", last.RamUsed, HardwareProfile.UsableRam, $"{last.RamUsed * 100.0 / HardwareProfile.UsableRam:0}%{stale}", () => "Scripts with large arrays use the most.");
        }
        return lines.ToImmutable();
    }

    /// <summary>
    /// The most sprites that could share one line: in each row of tiles, everything that stands there or
    /// can get there, the player, and the counts on screen where they can be over that row. Things are two sprites wide.
    /// The game relies on this never being too low, because it draws a room that stays within the limit in a simpler way.
    /// </summary>
    /// <param name="tens">Whether the counts may be over 9, which takes a third sprite in each corner.</param>
    /// <param name="rests">What becomes part of the background while it rests. Two of them may be on the move at once.</param>
    /// <param name="likely">In a long level, whether things that walk about are only counted near where they begin. The game itself may not rely on that.</param>
    /// <param name="flying">Whether to count what is swung, thrown or shot too, which is only there for a moment.</param>
    public static int SpritesOnALine(Project project, Room room, Target target = Target.GameGear, bool tens = false, bool flying = false, RestPlan? rests = null, bool likely = false)
    {
        var rows = new int[room.Height + 2];
        var open = Open(project, room);
        var resting = new int[rows.Length];
        if (room.IsLong) CountBesides(project, room, open, rows, likely);
        else foreach (var o in room.Objects)
            foreach (int y in Rows(project, room, o, open).Rows)
                // Seen from the side, any number of them can fall at once.
                if (room.Side || rests?.SureToRest(project, room, o.Kind, open) != true) rows[y] += 2;
                else if (resting[y]++ < 2) rows[y] += 2;
        var led = LedThrough(project, room);
        for (int y = 0; y < room.Height; y++)
        {
            // Only the lower half of the player is stopped by walls.
            bool walks = Enumerable.Range(0, room.Width).Any(x => open[y * room.Width + x] || y + 1 < room.Height && open[(y + 1) * room.Width + x]);
            if (walks || led.Contains(y)) rows[y] += 2;
        }
        if (project.Hud.Length > 0)
        {
            // They cover 16 pixels from the fourth line of the picture, wherever the picture is in the room.
            int view = HardwareProfile.For(target).ViewHeight / 8, over = Math.Max(0, (view - room.Height) / 2), scroll = Math.Max(0, room.Height - view);
            for (int y = Math.Max(0, -over); y <= 2 - over + scroll && y < room.Height; y++) rows[y] += (Math.Min(project.Hud.Length, HudItem.Most) + 1) / 2 * (tens ? 3 : 2);
        }
        if (flying)
        {
            int shooters = room.Objects.Count(o => Becomes(project, o.Kind).Any(k => k.Shot is not null));
            int extra = (project.Attack is null ? 0 : 2) + 2 * Math.Min(2, shooters);
            for (int y = 0; y < rows.Length; y++) rows[y] += extra;
        }
        return rows.Max();
    }

    /// <summary>In a long level, only things that can be in the picture at the same time share a line.</summary>
    private static void CountBesides(Project project, Room room, bool[] open, int[] rows, bool likely)
    {
        const int strays = 8; // how far most things get from where they begin
        var things = room.Objects.Select(o =>
        {
            var (its, from, to) = Rows(project, room, o, open);
            if (likely) (from, to) = (Math.Max(from, o.Path.Select(p => p.X).Append(o.X).Min() - strays), Math.Min(to, o.Path.Select(p => p.X).Append(o.X).Max() + strays));
            return (Rows: its, From: from, To: to);
        }).ToList();
        for (int y = 0; y < room.Height; y++)
        {
            var here = things.Where(t => t.Rows.Contains(y)).ToList();
            // The most are together where one of them is about to leave the picture at the left.
            if (here.Count > 0) rows[y] += 2 * Math.Min(Validator.ObjectsPerRoom, here.Max(h => here.Count(t => t.From < h.To + Room.AwakeColumns && t.To >= h.To)));
        }
    }

    /// <summary>Tiles that something may stand on at some time. A tile that an event changes counts as open, and so does every tile if a script could change them.</summary>
    private static bool[] Open(Project project, Room room)
    {
        var set = project.Tilesets[room.Tileset];
        var open = new bool[room.Width * room.Height];
        for (int i = 0; i < open.Length; i++) open[i] = !room.IsSolid(i % room.Width, i / room.Width, set);
        foreach (var part in PartsIn(project, room))
            if (part.Is == "script") { Array.Fill(open, true); break; }
            else if (part.Is == "set-tile" && part.Number("x") < room.Width && part.Number("y") < room.Height) open[part.Number("y") * room.Width + part.Number("x")] = true;
        return open;
    }

    /// <summary>
    /// The rows that events can walk the player through, also where there are walls. If walking into an area or
    /// searching it is what starts the event, the player cannot come from further away than that.
    /// </summary>
    private static HashSet<int> LedThrough(Project project, Room room)
    {
        var rows = new HashSet<int>();
        foreach (var rule in RulesIn(project, room))
        {
            var to = rule.Then.Where(p => p.Is == "walk-player").Select(p => p.Number("y")).ToList();
            if (to.Count == 0) continue;
            var from = rule.When.Is is "player-enters" or "player-searches" && !rule.Then.Any(p => p.Is == "script") ? room.Triggers.FirstOrDefault(t => t.Name == rule.When["trigger"]) : null;
            // The player stands on an area with the feet, which are lower than where a picture begins.
            int top = from is null ? 0 : Math.Min(from.Y - 1, to.Min()), bottom = from is null ? room.Height - 1 : Math.Max(from.Y + from.Height, to.Max() + 1);
            for (int y = Math.Max(0, top); y <= bottom && y < room.Height; y++) rows.Add(y);
        }
        return rows;
    }

    private static IEnumerable<EventRule> RulesIn(Project project, Room room) =>
        project.Events.Values.Where(e => e.Room is not { } id || project.Rooms.TryGetValue(id, out var r) && ReferenceEquals(r, room)).SelectMany(e => e.Rules);

    /// <summary>What events can do while this room is open.</summary>
    private static IEnumerable<EventPart> PartsIn(Project project, Room room) => RulesIn(project, room).SelectMany(r => r.Then);

    /// <summary>A kind, and what is left when it is beaten, and so on.</summary>
    private static List<ObjectKind> Becomes(Project project, string id)
    {
        var all = new List<ObjectKind>();
        for (string? next = id; next is not null && project.Objects.TryGetValue(next, out var kind) && !all.Contains(kind); next = kind.Leaves) all.Add(kind);
        return all;
    }

    /// <summary>The rows of tiles that an object covers in any place it can be, and the first and last column where it can begin.</summary>
    private static (HashSet<int> Rows, int From, int To) Rows(Project project, Room room, PlacedObject o, bool[] open)
    {
        var rows = RowsAlone(project, room, o, open);
        // An event can walk it from anywhere it may be, straight through walls.
        var led = PartsIn(project, room).Where(p => p.Is == "walk-object" && p["object"] == o.Name).Select(p => p.Number("y")).ToList();
        if (led.Count == 0) return rows;
        int top = Math.Min(led.Min(), rows.Rows.Min()), bottom = Math.Max(led.Max() + 1, rows.Rows.Max());
        return ([.. Enumerable.Range(top, Math.Min(room.Height, bottom + 1) - top)], 0, room.Width);
    }
    private static (HashSet<int> Rows, int From, int To) RowsAlone(Project project, Room room, PlacedObject o, bool[] open)
    {
        var kinds = Becomes(project, o.Kind);
        var starts = new List<(int X, int Y)> { (o.X, o.Y) };
        foreach (var part in PartsIn(project, room))
            if (part.Is == "move-object" && part["object"] == o.Name) starts.Add((part.Number("x"), part.Number("y")));
        // A hit can knock it off its path.
        if (kinds.All(k => k is { Moves: Movement.Path, Strength: 0 }))
        {
            // It never leaves the box round its stops, even when something makes it go another way.
            var stops = starts.Concat(o.Path.Select(s => (s.X, s.Y))).ToList();
            int top = stops.Min(s => s.Y), bottom = stops.Max(s => s.Y);
            return ([.. Enumerable.Range(top, Math.Max(0, Math.Min(room.Height, bottom + 2) - top))], stops.Min(s => s.X), stops.Max(s => s.X));
        }
        var seen = new HashSet<(int X, int Y)>(starts);
        if (kinds.Any(k => k.CanMove))
        {
            bool Fits(int x, int y) => x >= 0 && y >= 0 && x + 2 <= room.Width && y + 2 <= room.Height
                && open[y * room.Width + x] && open[y * room.Width + x + 1] && open[(y + 1) * room.Width + x] && open[(y + 1) * room.Width + x + 1];
            // Seen from the side, nothing goes up by itself but what follows a path, and those that walk turn back at an edge.
            bool falls = room.Side && kinds.All(k => k.Moves is not (Movement.Path or Movement.Guard)) && !PartsIn(project, room).Any(p => p.Is is "set-tile" or "script");
            bool overEdges = kinds.Any(k => k.Pushable || k.Strength > 0 && project.Attack is not null) || room.Objects.Any(x => Becomes(project, x.Kind).Any(k => k.Solid && k.Moves != Movement.Path && k.CanMove))
                || PartsIn(project, room).Any(p => p.Is is "move-object" or "walk-object");
            // It can also walk onto something solid that stands still or goes along its path.
            var tops = room.Objects.Where(x => x != o && Becomes(project, x.Kind).Any(k => k.Solid)).Select(x => x.Path.Append(new(x.X, x.Y)).ToList()).ToList();
            bool OnTop(int x, int y) => tops.Any(t => x > t.Min(s => s.X) - 2 && x < t.Max(s => s.X) + 2 && y + 2 >= t.Min(s => s.Y) && y + 2 <= t.Max(s => s.Y));
            var set = project.Tilesets[room.Tileset];
            int Floor(int x, int y) => y + 2 >= room.Height ? 2 : Enumerable.Range(x, 2).Count(c => !open[(y + 2) * room.Width + c] || room.IsLedge(c, y + 2, set));
            bool Goes((int X, int Y) from, int x, int y) => !falls || (y == from.Y ? overEdges || Floor(x, y) == 2 || OnTop(x, y) : y > from.Y && Floor(from.X, from.Y) == 0);
            var next = new Queue<(int X, int Y)>(starts);
            while (next.TryDequeue(out var at))
                foreach (var to in new[] { (at.X + 1, at.Y), (at.X - 1, at.Y), (at.X, at.Y + 1), (at.X, at.Y - 1) })
                    if (Fits(to.Item1, to.Item2) && Goes(at, to.Item1, to.Item2) && seen.Add(to)) next.Enqueue(to);
        }
        return ([.. seen.SelectMany(p => new[] { p.Y, p.Y + 1 }).Where(y => y >= 0 && y < room.Height)], seen.Min(p => p.X), seen.Max(p => p.X));
    }

    private static string TileAdvice(Project project, GameData data)
    {
        string set = data.TilesetBytes.MaxBy(t => t.Value).Key;
        var rooms = project.Rooms.Values.Where(r => r.Tileset == set).ToList();
        var (room, own) = rooms.Select(r => (r, r.Tiles.Select(t => t.Index).Distinct().Count(i => rooms.All(o => ReferenceEquals(o, r) || o.Tiles.All(t => t.Index != i))))).MaxBy(x => x.Item2);
        return rooms.Count == 1 ? $"\"{room.Name}\" uses every tile of \"{set}\". Use some of them twice, or mirror them."
            : $"{own} tiles of \"{set}\" are only used in \"{room.Name}\". Give that room its own set of tiles.";
    }

    /// <summary>Colours in use, for each palette the game loads.</summary>
    public static ImmutableArray<BudgetLine> Colours(Project project)
    {
        int Count(IEnumerable<ImmutableArray<byte>> pictures) => pictures.SelectMany(p => p).Distinct().Count();
        var lines = ImmutableArray.CreateBuilder<BudgetLine>();
        foreach (string id in project.Rooms.Values.Select(r => r.Tileset).Distinct().Order(StringComparer.Ordinal))
        {
            var used = project.Rooms.Values.Where(r => r.Tileset == id).SelectMany(r => r.Tiles).Select(t => t.Index).Distinct();
            int n = Count(used.Select(i => project.Tilesets[id].Tiles[i].Pixels));
            lines.Add(new($"Colours, {id}", n, 16, $"{n} of 16"));
        }
        int s = Count(GameData.KindsIn(project).Where(project.Objects.ContainsKey).Select(k => project.Objects[k].Sprite).Append(project.Settings.Player.Sprite).Distinct().SelectMany(i => project.Sprites[i].Frames).Select(f => f.RemoveAll(v => v == 0)));
        lines.Add(new("Colours, sprites", s, 15, $"{s} of 15"));
        return lines.ToImmutable();
    }
}
