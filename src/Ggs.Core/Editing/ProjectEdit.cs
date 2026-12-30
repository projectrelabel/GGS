using System.Collections.Immutable;
using System.Text;

namespace Ggs.Core.Editing;

/// <summary>Changes that touch more than one part of a project.</summary>
public static class ProjectEdit
{
    public static Project EditRoom(this Project project, string id, Func<Room, Room> edit)
    {
        var before = project.Rooms[id];
        var after = edit(before);
        return ReferenceEquals(before, after) ? project : project with { Rooms = project.Rooms.SetItem(id, after) };
    }

    /// <summary>Turns "Pump hall 2!" into "pump-hall-2", adding a number if that is taken.</summary>
    public static string NewId(string name, Func<string, bool> taken, string fallback = "item")
    {
        var s = new StringBuilder();
        foreach (char c in name.ToLowerInvariant())
            if (char.IsAsciiLetterOrDigit(c)) s.Append(c);
            else if (s.Length > 0 && s[^1] != '-') s.Append('-');
        string id = s.ToString().Trim('-');
        if (id.Length == 0 || !char.IsAsciiLetter(id[0])) id = (fallback + "-" + id).Trim('-');
        if (id.Length > 32) id = id[..32].Trim('-');
        if (!taken(id)) return id;
        for (int n = 2; ; n++) if (!taken($"{id}-{n}")) return $"{id}-{n}";
    }

    /// <summary>An empty room with walls around it, using the given room's tileset.</summary>
    public static (Project Project, string Id) AddRoom(Project project, string name, string like, MapPosition? position = null)
    {
        string id = NewId(name, project.Rooms.ContainsKey, "room");
        var model = project.Rooms[like];
        var set = project.Tilesets[model.Tileset];
        // The tile most often used at the edge of the example room is a good guess for a wall, and inside it for a floor.
        var edge = Common(model, true, set) ?? default;
        var floor = Common(model, false, set) ?? default;
        const int w = 20, h = 18;
        var room = new Room
        {
            Name = name, Tileset = model.Tileset, Width = w, Height = h, Position = position,
            Tiles = [.. RoomEdit.Cells(new(0, 0, w, h)).Select(c => c.X is 0 or w - 1 || c.Y is 0 or h - 1 ? edge : floor)],
        };
        return (project with { Rooms = project.Rooms.Add(id, room) }, id);
    }

    private static Cell? Common(Room room, bool solid, Tileset set) =>
        room.Tiles.Where(t => set.Tiles[t.Index].Solid == solid).GroupBy(t => t).OrderByDescending(g => g.Count()).Select(g => (Cell?)g.Key).FirstOrDefault();

    public static (Project Project, string Id) DuplicateRoom(Project project, string id)
    {
        var room = project.Rooms[id];
        string copy = NewId(id, project.Rooms.ContainsKey);
        return (project with
        {
            Rooms = project.Rooms.Add(copy, room with { Name = room.Name + " copy", Position = room.Position is { } p ? new(p.X, p.Y + 1) : null }),
        }, copy);
    }

    /// <summary>Removes the room and every exit that leads to it. The last room and the first room of the game stay.</summary>
    public static Project DeleteRoom(Project project, string id)
    {
        if (project.Settings.Player.Room == id || project.Rooms.Count == 1) return project;
        var rooms = project.Rooms.Remove(id);
        foreach (var (other, room) in rooms)
            if (room.Exits.Any(e => e.To == id)) rooms = rooms.SetItem(other, room with { Exits = [.. room.Exits.Where(e => e.To != id)] });
        // Its own events have nothing left to act on. Others that lead here are reported by the checker, since only the user knows where they should go.
        return project with { Rooms = rooms, Events = project.Events.RemoveRange(project.Events.Where(e => e.Value.Room == id).Select(e => e.Key)) };
    }

    /// <summary>
    /// Joins two rooms with a door in the middle of the facing walls, in both directions. Uses the
    /// tileset's door tile if it has one, and otherwise the floor.
    /// </summary>
    public static Project Connect(Project project, string from, string to)
    {
        if (from == to) return project;
        var a = project.Rooms[from];
        var b = project.Rooms[to];
        int rowA = a.Height / 2, rowB = b.Height / 2;
        a = Door(project, a, a.Width - 1, rowA) with { Exits = a.Exits.Add(new(a.Width - 1, rowA, 1, 2, to, 1, rowB - 1)) };
        b = Door(project, b, 0, rowB) with { Exits = b.Exits.Add(new(0, rowB, 1, 2, from, a.Width - 4, rowA - 1)) };
        return project with { Rooms = project.Rooms.SetItem(from, a).SetItem(to, b) };
    }

    private static Room Door(Project project, Room room, int x, int y) => OpenWall(project, room, [(x, y), (x, y + 1)]);

    /// <summary>Puts a door in solid cells, or floor where the tileset has none, so that an exit can be reached.</summary>
    public static Room OpenWall(Project project, Room room, IEnumerable<(int X, int Y)> cells)
    {
        var set = project.Tilesets[room.Tileset];
        int door = -1;
        for (int i = 0; i < set.Tiles.Length && door < 0; i++) if (set.Tiles[i] is { Name: "door", Solid: false }) door = i;
        var tile = door >= 0 ? new Cell(door) : Common(room, false, set) ?? default;
        var solid = cells.Where(c => room.IsSolid(c.X, c.Y, set)).ToList();
        return RoomEdit.SetSolid(RoomEdit.Paint(room, solid, tile), solid, null);
    }

    public static Project SetPlayerStart(Project project, string room, int x, int y)
    {
        var r = project.Rooms[room];
        var start = project.Settings.Player with { Room = room, X = Math.Clamp(x, 0, r.Width - 2), Y = Math.Clamp(y, 0, r.Height - 2) };
        return start == project.Settings.Player ? project : project with { Settings = project.Settings with { Player = start } };
    }

    /// <summary>The same game, but starting in this room: where the player would arrive, or else the first free space.</summary>
    public static Project StartIn(Project project, string roomId)
    {
        if (project.Settings.Player.Room == roomId) return project;
        var arrival = project.Rooms.Values.SelectMany(r => r.Exits).FirstOrDefault(e => e.To == roomId);
        if (arrival is not null) return SetPlayerStart(project, roomId, arrival.ToX, arrival.ToY);
        var room = project.Rooms[roomId];
        var set = project.Tilesets[room.Tileset];
        foreach (var (x, y) in RoomEdit.Cells(new(0, 0, room.Width - 1, room.Height - 1)))
            if (RoomEdit.Cells(new(x, y, 2, 2)).All(c => !room.IsSolid(c.X, c.Y, set)) && !room.Exits.Any(e => x < e.X + e.Width && x + 2 > e.X && y < e.Y + e.Height && y + 2 > e.Y))
                return SetPlayerStart(project, roomId, x, y);
        return SetPlayerStart(project, roomId, 1, 1); // the checks before a build explain that there is no room to stand
    }

    /// <summary>Map places for every room: the stored ones, then a tree outwards from the first room for the rest.</summary>
    public static Dictionary<string, MapPosition> MapLayout(Project project)
    {
        var places = project.Rooms.Where(r => r.Value.Position is not null).ToDictionary(r => r.Key, r => r.Value.Position!);
        var used = places.Values.ToHashSet();
        var queue = new Queue<(string Id, MapPosition Near)>([(project.Settings.Player.Room, new(0, 0)), .. project.Rooms.Keys.Select(k => (k, new MapPosition(0, 0)))]);
        var seen = new HashSet<string>();
        while (queue.Count > 0)
        {
            // Finish everything joined to the first room before placing the rooms that nothing leads to.
            var (id, near) = queue.Dequeue();
            if (!project.Rooms.TryGetValue(id, out var room) || !seen.Add(id)) continue;
            if (!places.TryGetValue(id, out var place))
            {
                place = near;
                while (!used.Add(place)) place = place with { Y = place.Y + 1 };
                places[id] = place;
            }
            var joined = room.Exits.Select(e => (e.To, new MapPosition(place.X + 1, place.Y))).ToList();
            var rest = queue.ToList();
            queue.Clear();
            foreach (var next in joined.Concat(rest)) queue.Enqueue(next);
        }
        return places;
    }

    // ---- Things in rooms, and the events that name them

    /// <summary>"Crate", then "Crate 2", and so on.</summary>
    public static string NewName(string name, IEnumerable<string> taken)
    {
        var used = taken.ToHashSet();
        if (!used.Contains(name)) return name;
        for (int n = 2; ; n++) if (!used.Contains($"{name} {n}")) return $"{name} {n}";
    }

    public static Project RenameObject(Project project, string roomId, int index, string name)
    {
        var room = project.Rooms[roomId];
        var o = room.Objects[index];
        if (name.Length == 0 || name == o.Name || room.Objects.Any(x => x.Name == name)) return project;
        return RenameInEvents(project.EditRoom(roomId, r => r with { Objects = r.Objects.SetItem(index, o with { Name = name }) }), FieldType.Object, roomId, o.Name, name);
    }

    public static Project RenameTrigger(Project project, string roomId, int index, string name)
    {
        var room = project.Rooms[roomId];
        var t = room.Triggers[index];
        if (name.Length == 0 || name == t.Name || room.Triggers.Any(x => x.Name == name)) return project;
        return RenameInEvents(project.EditRoom(roomId, r => r with { Triggers = r.Triggers.SetItem(index, t with { Name = name }) }), FieldType.Trigger, roomId, t.Name, name);
    }

    public static Project RenameVariable(Project project, string from, string to)
    {
        if (!ProjectStore.IsValidId(to) || project.Variables.Any(v => v.Name == to)) return project;
        return RenameInEvents(project with { Variables = [.. project.Variables.Select(v => v.Name == from ? v with { Name = to } : v)] }, FieldType.Variable, null, from, to);
    }

    /// <param name="roomId">Only events of this room, or null for all of them.</param>
    private static Project RenameInEvents(Project project, FieldType type, string? roomId, string from, string to)
    {
        EventPart Part(EventPart p)
        {
            foreach (var f in EventCatalogue.Find(p.Is)?.Fields ?? [])
                if (f.Type == type && p[f.Name] == from) p = p.With(f.Name, to);
            return p;
        }
        foreach (var (id, sheet) in project.Events)
        {
            if (roomId is not null && sheet.Room != roomId) continue;
            var next = sheet with { Rules = [.. sheet.Rules.Select(r => new EventRule(Part(r.When), [.. r.If.Select(Part)], [.. r.Then.Select(Part)]))] };
            if (!next.Rules.SelectMany(r => r.If.Add(r.When).AddRange(r.Then)).SequenceEqual(sheet.Rules.SelectMany(r => r.If.Add(r.When).AddRange(r.Then)), ReferenceEqualityComparer.Instance))
                project = project with { Events = project.Events.SetItem(id, next) };
        }
        return project;
    }
}
