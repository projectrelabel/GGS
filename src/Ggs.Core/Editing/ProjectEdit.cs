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
        var wall = Block(model, set);
        Cell At(int x, int y) => wall is null ? x is 0 or w - 1 || y is 0 or h - 1 ? edge : floor
            : x is < 2 or >= w - 2 || y is < 2 or >= h - 2 ? wall[y % 2 * 2 + x % 2] : floor;
        var room = new Room
        {
            Name = name, Tileset = model.Tileset, Width = w, Height = h, Position = position,
            Tiles = [.. RoomEdit.Cells(new(0, 0, w, h)).Select(c => At(c.X, c.Y))],
        };
        return (project with { Rooms = project.Rooms.Add(id, room) }, id);
    }

    /// <summary>The four tiles of a wall made of large blocks, such as trees, or null when most of the wall is something else.</summary>
    private static Cell[]? Block(Room room, Tileset set)
    {
        if (room.Width < 4 || room.Height < 4) return null;
        Cell At(int x, int y) => room.Tiles[y * room.Width + x];
        Cell[] block = [At(0, 0), At(1, 0), At(0, 1), At(1, 1)];
        if (block.Distinct().Count() < 4 || block.Any(c => !set.Tiles[c.Index].Solid)) return null;
        var ring = RoomEdit.Cells(new(0, 0, room.Width, room.Height)).Where(c => c.X < 2 || c.Y < 2 || c.X >= room.Width - 2 || c.Y >= room.Height - 2).ToList();
        return ring.Count(c => At(c.X, c.Y) == block[c.Y % 2 * 2 + c.X % 2]) * 4 >= ring.Count * 3 ? block : null;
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
        project = Screen.Change(project, s => s.Room == id ? s with { Room = null } : s);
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
        // In a wall of large blocks, the way through takes out whole ones.
        int Row(Room r) => Block(r, project.Tilesets[r.Tileset]) is null ? r.Height / 2 : r.Height / 4 * 2;
        int rowA = Row(a), rowB = Row(b);
        a = Door(project, a, rowA, right: true) with { Exits = a.Exits.Add(new(a.Width - 1, rowA, 1, 2, to, 1, rowB - 1)) };
        b = Door(project, b, rowB, right: false) with { Exits = b.Exits.Add(new(0, rowB, 1, 2, from, a.Width - 4, rowA - 1)) };
        return project with { Rooms = project.Rooms.SetItem(from, a).SetItem(to, b) };
    }

    /// <summary>Opens the wall at the side of a room, through to the first open floor when the wall is thick.</summary>
    private static Room Door(Project project, Room room, int y, bool right)
    {
        const int thickest = 4;
        var set = project.Tilesets[room.Tileset];
        int X(int depth) => right ? room.Width - 1 - depth : depth;
        int deep = 1;
        while (deep < Math.Min(thickest, room.Width) && (room.IsSolid(X(deep), y, set) || room.IsSolid(X(deep), y + 1, set))) deep++;
        return OpenWall(project, room, Enumerable.Range(0, deep).SelectMany(d => new[] { (X(d), y), (X(d), y + 1) }));
    }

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

    /// <summary>Whether the player could stand with a corner here: clear of walls and of exits.</summary>
    public static bool CanStand(Project project, string room, int x, int y)
    {
        var r = project.Rooms[room];
        var set = project.Tilesets[r.Tileset];
        return x >= 0 && y >= 0 && x + 2 <= r.Width && y + 2 <= r.Height && RoomEdit.Cells(new(x, y, 2, 2)).All(c => !r.IsSolid(c.X, c.Y, set))
            && !r.Exits.Any(e => x < e.X + e.Width && x + 2 > e.X && y < e.Y + e.Height && y + 2 > e.Y);
    }

    /// <summary>The same game, but starting in this room: where the player would arrive, or else the first free space.</summary>
    public static Project StartIn(Project project, string roomId)
    {
        if (project.Settings.Player.Room == roomId) return project;
        var arrival = project.Rooms.Values.SelectMany(r => r.Exits).FirstOrDefault(e => e.To == roomId);
        if (arrival is not null) return SetPlayerStart(project, roomId, arrival.ToX, arrival.ToY);
        var room = project.Rooms[roomId];
        foreach (var (x, y) in RoomEdit.Cells(new(0, 0, room.Width - 1, room.Height - 1)))
            if (CanStand(project, roomId, x, y))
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

    /// <summary>Puts a copy of an object into a room, as near to a place as fits. The way it walks comes along.</summary>
    public static Room PasteObject(Room room, PlacedObject o, int x, int y)
    {
        x = Math.Clamp(x, 0, room.Width - 2);
        y = Math.Clamp(y, 0, room.Height - 2);
        var path = o.Path.Select(p => new MapPosition(Math.Clamp(p.X + x - o.X, 0, room.Width - 2), Math.Clamp(p.Y + y - o.Y, 0, room.Height - 2)));
        return room with { Objects = room.Objects.Add(o with { Name = CopyName(o.Name, room.Objects.Select(x => x.Name)), X = x, Y = y, Path = [.. path] }) };
    }

    public static Room PasteTrigger(Room room, Trigger t, int x, int y)
    {
        var (w, h) = (Math.Min(t.Width, room.Width), Math.Min(t.Height, room.Height));
        return room with { Triggers = room.Triggers.Add(new(CopyName(t.Name, room.Triggers.Select(x => x.Name)), Math.Clamp(x, 0, room.Width - w), Math.Clamp(y, 0, room.Height - h), w, h)) };
    }

    /// <summary>A copy of "Crate 2" is the next free crate, not "Crate 2 2".</summary>
    public static string CopyName(string name, IEnumerable<string> taken)
    {
        var used = taken.ToHashSet();
        if (!used.Contains(name)) return name;
        int space = name.LastIndexOf(' ');
        return NewName(space > 0 && int.TryParse(name.AsSpan(space + 1), System.Globalization.NumberStyles.None, null, out _) ? name[..space] : name, used);
    }

    /// <summary>What an event's rules name that its room does not have: objects, areas and tiles.</summary>
    public static ImmutableArray<string> Missing(Project project, string? roomId, IEnumerable<EventRule> rules)
    {
        var room = roomId is null ? null : project.Rooms.GetValueOrDefault(roomId);
        return [.. rules.SelectMany(r => r.If.Add(r.When).AddRange(r.Then)).SelectMany(p => (EventCatalogue.Find(p.Is)?.Fields ?? []).Where(f => p[f.Name].Length > 0 && f.Type switch
        {
            FieldType.Object => room?.Objects.Any(o => o.Name == p[f.Name]) != true,
            FieldType.Trigger => room?.Triggers.Any(t => t.Name == p[f.Name]) != true,
            FieldType.Tile => room is null || ProjectStore.FindTile(project.Tilesets[room.Tileset], p[f.Name]) is null,
            _ => false,
        }).Select(f => p[f.Name])).Distinct()];
    }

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
        string? Now(string? name) => name == from ? to : name;
        project = Screen.Change(project, s => s with { Entries = [.. s.Entries.Select(e => e with { Done = Now(e.Done), Needs = Now(e.Needs) })] });
        return RenameInEvents(project with
        {
            Variables = [.. project.Variables.Select(v => v.Name == from ? v with { Name = to } : v)],
            Health = project.Health == from ? to : project.Health,
            Attack = project.Attack is { } a && a.Needs == from ? a with { Needs = to } : project.Attack,
            Hud = [.. project.Hud.Select(h => h.Variable == from ? h with { Variable = to } : h)],
            Objects = project.Objects.SetItems(project.Objects.Where(o => o.Value.Counter == from).Select(o => KeyValuePair.Create(o.Key, o.Value with { Counter = to }))),
        }, FieldType.Variable, null, from, to);
    }

    /// <summary>Gives someone another name, and the short name that events and scripts use with it.</summary>
    public static Project RenameSpeaker(Project project, string id, string name)
    {
        var speaker = project.Speakers[id] with { Name = name };
        var others = project.Speakers.Remove(id);
        string to = NewId(name, others.ContainsKey, "person");
        return RenameInEvents(project with { Speakers = others.Add(to, speaker) }, FieldType.Speaker, null, id, to);
    }

    /// <summary>Takes someone out of the game. Their words stay, spoken by nobody.</summary>
    public static Project DeleteSpeaker(Project project, string id) =>
        RenameInEvents(project with { Speakers = project.Speakers.Remove(id) }, FieldType.Speaker, null, id, "");

    // ---- Chapter screens

    /// <summary>Adds an event that shows a chapter screen when a room starts. One without choices is shown only the first time.</summary>
    public static (Project Project, string Event) ShowCard(Project project, string card, string room)
    {
        var screen = project.Cards[card];
        var show = EventPart.Of("show-screen", ("screen", card));
        var rule = new EventRule(EventPart.Of("room-starts"), [], [show]);
        if (screen.Entries.IsEmpty)
        {
            string seen = NewId("seen-" + card, id => project.Variables.Any(v => v.Name == id));
            project = project with { Variables = project.Variables.Add(new(seen)) };
            rule = new(rule.When, [EventPart.Of("variable-is", ("variable", seen), ("compare", "equal to"), ("value", "0"))], [EventPart.Of("set", ("variable", seen), ("value", "1")), show]);
        }
        string name = NewName("Show " + screen.Title, project.Events.Values.Select(e => e.Name)), id = NewId(name, project.Events.ContainsKey, "event");
        return (project with { Events = project.Events.Add(id, new(name, room, [rule])) }, id);
    }

    // ---- Health, counts, and things that move

    /// <summary>What a count is usually called, and the picture that goes with it.</summary>
    public static readonly ImmutableArray<(string Variable, HudIcon Icon)> UsualCounts = [("coins", HudIcon.Coin), ("keys", HudIcon.Key), ("gems", HudIcon.Gem), ("stars", HudIcon.Star)];

    /// <summary>Makes sure the variable exists, and shows it on screen the first time if there is space.</summary>
    public static Project Count(Project project, string variable)
    {
        if (project.Variables.Any(v => v.Name == variable)) return project;
        project = project with { Variables = project.Variables.Add(new(variable)) };
        return project.Hud.Length >= HudItem.Most ? project
            : project with { Hud = project.Hud.Add(new(variable, UsualCounts.Where(c => c.Variable == variable).Select(c => c.Icon).FirstOrDefault(HudIcon.None))) };
    }

    /// <summary>Gives the player three hearts, unless they have health already.</summary>
    public static Project TurnOnHealth(Project project)
    {
        if (project.Health is not null) return project;
        const string name = "health";
        var found = project.Variables.FirstOrDefault(v => v.Name == name);
        return project with
        {
            Health = name,
            Variables = found is null ? project.Variables.Add(new(name, 3)) : found.Start == 0 ? project.Variables.Replace(found, found with { Start = 3 }) : project.Variables,
            Hud = project.Hud.Any(h => h.Variable == name) || project.Hud.Length >= HudItem.Most ? project.Hud : project.Hud.Insert(0, new(name, HudIcon.Heart)),
        };
    }

    /// <summary>Health goes, and with it whatever hurt the player. The variable stays, because events may use it.</summary>
    public static Project TurnOffHealth(Project project) => project with
    {
        Health = null,
        Hud = project.Hud.RemoveAll(h => h.Variable == project.Health),
        Objects = project.Objects.SetItems(project.Objects.Where(o => o.Value.Touch == TouchAction.Hurt).Select(o => KeyValuePair.Create(o.Key, o.Value with { Touch = TouchAction.None })))
            .SetItems(project.Objects.Where(o => o.Value.Shot is not null).Select(o => KeyValuePair.Create(o.Key, o.Value with { Shot = null, ShotSound = null, Touch = o.Value.Touch == TouchAction.Hurt ? TouchAction.None : o.Value.Touch }))),
    };

    /// <summary>Changes how a kind moves. Those that start to walk a path are each given somewhere to walk to.</summary>
    public static Project SetMovement(Project project, string kind, Movement moves)
    {
        var k = project.Objects[kind];
        project = project with { Objects = project.Objects.SetItem(kind, k with { Moves = moves, Pushable = k.Pushable && moves == Movement.None }) };
        if (moves is Movement.Path or Movement.Guard)
            foreach (var (id, room) in project.Rooms)
                if (room.Objects.Any(o => o.Kind == kind && o.Path.IsEmpty))
                    project = project with { Rooms = project.Rooms.SetItem(id, room with { Objects = [.. room.Objects.Select(o => o.Kind == kind && o.Path.IsEmpty ? AddStop(project, room, o) : o)] }) };
        return project;
    }

    /// <summary>Adds a stop a little way on from the last one, in whichever direction is most open.</summary>
    public static PlacedObject AddStop(Project project, Room room, PlacedObject o)
    {
        if (o.Path.Length >= PlacedObject.MostStops) return o;
        var set = project.Tilesets[room.Tileset];
        var from = o.Path.IsEmpty ? new MapPosition(o.X, o.Y) : o.Path[^1];
        var (best, most) = (from, 0);
        // A path of one stop goes on across, and one that already does turns the corner.
        bool across = o.Path.IsEmpty || o.Path.Length > 1 && o.Path[^1].X == o.Path[^2].X || o.Path.Length == 1 && o.Path[0].X == o.X;
        foreach (var (dx, dy) in across ? new[] { (1, 0), (-1, 0), (0, 1), (0, -1) } : [(0, 1), (0, -1), (1, 0), (-1, 0)])
        {
            int far = 0;
            while (far < 5 && Open(from.X + dx * (far + 1), from.Y + dy * (far + 1))) far++;
            if (far > most) (best, most) = (new(from.X + dx * far, from.Y + dy * far), far);
        }
        return o with { Path = o.Path.Add(best) };

        bool Open(int x, int y) => x >= 0 && y >= 0 && x + 2 <= room.Width && y + 2 <= room.Height && RoomEdit.Cells(new(x, y, 2, 2)).All(c => !room.IsSolid(c.X, c.Y, set));
    }

    /// <summary>How many things count with a variable: lines of events, kinds of object, and the player's health.</summary>
    public static int CountVariableUses(Project project, string name) =>
        project.Events.Values.SelectMany(e => e.Rules).SelectMany(r => r.If.Add(r.When).AddRange(r.Then)).Count(p => EventCatalogue.Find(p.Is)?.Fields.Any(f => f.Type == FieldType.Variable && p[f.Name] == name) == true)
        + project.Objects.Values.Count(o => o.Touch is TouchAction.Collect or TouchAction.Unlock && o.Counter == name) + (project.Health == name ? 1 : 0) + (project.Attack?.Needs == name ? 1 : 0)
        + Screen.All(project).SelectMany(s => s.Screen.Entries).Sum(e => (e.Done == name ? 1 : 0) + (e.Needs == name ? 1 : 0));

    /// <summary>True if no room holds one, nothing leaves one behind, and no event names it.</summary>
    public static bool IsKindUnused(Project project, string kind) =>
        !project.Rooms.Values.Any(r => r.Objects.Any(o => o.Kind == kind)) && !project.Objects.Values.Any(o => o.Leaves == kind)
        && !project.Events.Values.SelectMany(e => e.Rules).SelectMany(r => r.If.Add(r.When)).Any(p => p["kind"] == kind);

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
