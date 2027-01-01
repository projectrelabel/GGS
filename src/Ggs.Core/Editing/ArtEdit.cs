using System.Collections.Immutable;

namespace Ggs.Core.Editing;

/// <summary>Drawing on a tile or a sprite frame, and changes to sets of them that keep rooms, events and animations pointing at the right picture.</summary>
public static class ArtEdit
{
    // ---- Pixels. Every method returns the same array when nothing changed.

    public static ImmutableArray<byte> Draw(ImmutableArray<byte> pixels, int width, IEnumerable<(int X, int Y)> points, byte colour)
    {
        ImmutableArray<byte>.Builder? next = null;
        foreach (var (x, y) in points)
        {
            int i = y * width + x;
            if (x < 0 || x >= width || y < 0 || i >= pixels.Length || (next?[i] ?? pixels[i]) == colour) continue;
            (next ??= pixels.ToBuilder())[i] = colour;
        }
        return next?.MoveToImmutable() ?? pixels;
    }

    public static ImmutableArray<byte> Fill(ImmutableArray<byte> pixels, int width, int x, int y, byte colour)
    {
        int height = pixels.Length / width;
        if (x < 0 || y < 0 || x >= width || y >= height || pixels[y * width + x] is var old && old == colour) return pixels;
        old = pixels[y * width + x];
        var next = pixels.ToArray();
        var waiting = new Stack<(int X, int Y)>([(x, y)]);
        while (waiting.TryPop(out var p))
        {
            if (p.X < 0 || p.Y < 0 || p.X >= width || p.Y >= height || next[p.Y * width + p.X] != old) continue;
            next[p.Y * width + p.X] = colour;
            waiting.Push((p.X + 1, p.Y)); waiting.Push((p.X - 1, p.Y)); waiting.Push((p.X, p.Y + 1)); waiting.Push((p.X, p.Y - 1));
        }
        return [.. next];
    }

    /// <summary>Moves the picture, bringing what leaves one side back on the other. This is how the joins of a repeating tile are checked.</summary>
    public static ImmutableArray<byte> Shift(ImmutableArray<byte> pixels, int width, int dx, int dy)
    {
        int height = pixels.Length / width;
        var next = new byte[pixels.Length];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++) next[((y + dy) % height + height) % height * width + ((x + dx) % width + width) % width] = pixels[y * width + x];
        return [.. next];
    }

    // ---- Tiles

    public static Project EditTileset(this Project project, string id, Func<Tileset, Tileset> edit) => project with { Tilesets = project.Tilesets.SetItem(id, edit(project.Tilesets[id])) };
    public static Project EditTile(this Project project, string id, int index, Func<Tile, Tile> edit) => project.EditTileset(id, t => t with { Tiles = t.Tiles.SetItem(index, edit(t.Tiles[index])) });

    public static int CountUses(Project project, string id, int index) =>
        project.Rooms.Values.Where(r => r.Tileset == id).Sum(r => r.Tiles.Count(t => t.Index == index)) + SetTiles(project, id).Count(p => ProjectStore.FindTile(project.Tilesets[id], p["tile"])?.Index == index);

    private static IEnumerable<EventPart> SetTiles(Project project, string id) =>
        project.Events.Values.Where(e => e.Room is not null && project.Rooms.TryGetValue(e.Room, out var room) && room.Tileset == id).SelectMany(e => e.Rules).SelectMany(r => r.Then).Where(p => p.Is == "set-tile");

    /// <summary>Takes a tile out. Rooms that used it show the first tile instead, and everything else keeps its picture.</summary>
    public static Project RemoveTile(Project project, string id, int index)
    {
        var set = project.Tilesets[id];
        if (set.Tiles.Length == 1) return project;
        // A tile that moved through the picture has one less to move through.
        var next = set with { Tiles = [.. set.Tiles.Select((t, i) => i < index && i + t.Frames > index ? t with { Frames = t.Frames - 1 } : t).Where((_, i) => i != index)] };
        return Renumber(project, id, next, i => i == index ? null : i > index ? i - 1 : i);
    }

    /// <summary>One more picture for a tile that moves, to begin with a copy of its last. It goes right after the others.</summary>
    public static Project AddPicture(Project project, string id, int index)
    {
        var set = project.Tilesets[id];
        var tile = set.Tiles[index];
        int at = Math.Min(index + tile.Frames, set.Tiles.Length);
        if (tile.Frames >= Tile.MostFrames) return project;
        var tiles = set.Tiles.Select((t, i) => i == index || i < at && i + t.Frames > at ? t with { Frames = Math.Min(Tile.MostFrames, t.Frames + 1) } : t).ToList();
        tiles.Insert(at, new(null, tile.Solid, set.Tiles[at - 1].Pixels));
        return Renumber(project, id, set with { Tiles = [.. tiles] }, i => i >= at ? i + 1 : i);
    }

    /// <summary>Changes a set, and everything that points at its tiles by their number.</summary>
    /// <param name="to">The new number of a tile, or null if it is gone.</param>
    private static Project Renumber(Project project, string id, Tileset next, Func<int, int?> to)
    {
        var set = project.Tilesets[id];
        Cell Moved(Cell c) => to(c.Index) is { } n ? c with { Index = n } : default;
        string Written(string text)
        {
            if (ProjectStore.FindTile(set, text) is not { } cell) return text;
            var moved = Moved(cell);
            return (next.Tiles[moved.Index].Name ?? $"#{moved.Index}") + moved.Suffix;
        }
        return project with
        {
            Tilesets = project.Tilesets.SetItem(id, next with { Groups = [.. next.Groups.Select(g => g with { Tiles = [.. g.Tiles.Select(Moved)] })] }),
            Rooms = project.Rooms.SetItems(project.Rooms.Where(r => r.Value.Tileset == id).Select(r => KeyValuePair.Create(r.Key, r.Value with
            {
                Tiles = [.. r.Value.Tiles.Select(Moved)],
                Legend = r.Value.Legend.Where(l => to(l.Value.Index) is not null).ToImmutableDictionary(l => l.Key, l => Moved(l.Value)),
            }))),
            Events = EditSetTiles(project, id, Written),
        };
    }

    /// <param name="name">A usable name, or null for none.</param>
    public static Project RenameTile(Project project, string id, int index, string? name)
    {
        var set = project.Tilesets[id];
        if (name == set.Tiles[index].Name || name is not null && (!ProjectStore.IsValidId(name) || set.Tiles.Any(t => t.Name == name))) return project;
        return project.EditTile(id, index, t => t with { Name = name }) with
        {
            Events = EditSetTiles(project, id, text => ProjectStore.FindTile(set, text) is { } cell && cell.Index == index ? (name ?? $"#{index}") + cell.Suffix : text),
        };
    }

    private static ImmutableSortedDictionary<string, EventSheet> EditSetTiles(Project project, string id, Func<string, string> edit) =>
        project.Events.SetItems(project.Events.Where(e => e.Value.Room is { } room && project.Rooms.TryGetValue(room, out var r) && r.Tileset == id).Select(e => KeyValuePair.Create(e.Key, e.Value with
        {
            Rules = [.. e.Value.Rules.Select(r => r with { Then = [.. r.Then.Select(p => p.Is == "set-tile" ? p.With("tile", edit(p["tile"])) : p)] })],
        })));

    // ---- Groups of tiles

    /// <summary>Keeps some tiles as one piece, under a name that no other group of the set has.</summary>
    public static Project AddGroup(Project project, string id, string name, Stamp stamp, bool joins = false) => project.EditTileset(id, t => t with
    {
        Groups = t.Groups.Add(new(ProjectEdit.NewName(name, t.Groups.Select(g => g.Name)), stamp.Width, stamp.Height, stamp.Tiles, stamp.Solid) { Joins = joins && Joining.CanShow(stamp.Width, stamp.Height) }),
    });

    public static Project RenameGroup(Project project, string id, int index, string name)
    {
        name = name.Trim();
        var groups = project.Tilesets[id].Groups;
        if (name.Length == 0 || name == groups[index].Name) return project;
        return project.EditTileset(id, t => t with { Groups = groups.SetItem(index, groups[index] with { Name = ProjectEdit.NewName(name, groups.RemoveAt(index).Select(g => g.Name)) }) });
    }

    /// <summary>Whether its edges and corners are picked while it is painted.</summary>
    public static Project SetJoins(Project project, string id, int index, bool joins) => project.EditTileset(id, t =>
        t.Groups[index] is var g && g.Joins != joins && (!joins || Joining.CanShow(g.Width, g.Height)) ? t with { Groups = t.Groups.SetItem(index, g with { Joins = joins }) } : t);

    public static Project RemoveGroup(Project project, string id, int index) => project.EditTileset(id, t => t with { Groups = t.Groups.RemoveAt(index) });

    /// <summary>A new set to start drawing in: a floor and a wall in the colours of an existing set.</summary>
    public static (Project Project, string Id) AddTileset(Project project, string name, Palette palette, ImmutableArray<Tile>? tiles = null)
    {
        string id = ProjectEdit.NewId(name, i => project.Tilesets.ContainsKey(i) || project.Palettes.ContainsKey(i), "tiles");
        return (project with
        {
            Palettes = project.Palettes.Add(id, palette),
            Tilesets = project.Tilesets.Add(id, new(id + ".png", id, 8, tiles ?? [new("floor", false, Plain(0)), new("wall", true, Plain(1))])),
        }, id);
    }

    private static ImmutableArray<byte> Plain(byte colour) => [.. Enumerable.Repeat(colour, 64)];

    /// <summary>Uses another set for a room. Tiles are matched by name, then by number.</summary>
    public static Project ChangeTileset(Project project, string roomId, string id)
    {
        var room = project.Rooms[roomId];
        if (room.Tileset == id) return project;
        var (from, to) = (project.Tilesets[room.Tileset], project.Tilesets[id]);
        Cell Match(Cell c)
        {
            string? name = from.Tiles[c.Index].Name;
            int found = name is null ? -1 : to.Tiles.ToList().FindIndex(t => t.Name == name);
            return c with { Index = found >= 0 ? found : c.Index < to.Tiles.Length ? c.Index : 0 };
        }
        return project.EditRoom(roomId, r => r with { Tileset = id, Tiles = [.. r.Tiles.Select(Match)], Legend = ImmutableDictionary<char, Cell>.Empty });
    }

    // ---- Sprites

    public static Project EditSprite(this Project project, string id, Func<Sprite, Sprite> edit) => project with { Sprites = project.Sprites.SetItem(id, edit(project.Sprites[id])) };

    public static (Project Project, string Id) AddSprite(Project project, string name, ImmutableArray<ImmutableArray<byte>>? frames = null)
    {
        string id = ProjectEdit.NewId(name, project.Sprites.ContainsKey, "sprite");
        // Everything that moves shares the player's sixteen colours; the hardware has no more to give.
        string palette = project.Sprites[project.Settings.Player.Sprite].Palette;
        var animations = ImmutableSortedDictionary<string, ImmutableArray<Cell>>.Empty.Add("idle", [new(0)]);
        return (project with { Sprites = project.Sprites.Add(id, new(id + ".png", palette, 16, 16, frames ?? [[.. new byte[256]]], animations)) }, id);
    }

    // ---- Names

    /// <summary>Gives a sprite another name, and tells everything that shows it. The name is turned into a usable one, and into another if it is taken.</summary>
    public static (Project Project, string Id) RenameSprite(Project project, string id, string typed)
    {
        var others = project.Sprites.Remove(id);
        string to = ProjectEdit.NewId(typed, others.ContainsKey, "sprite");
        if (to == id) return (project, id);
        string? Now(string? name) => name == id ? to : name;
        var sprite = project.Sprites[id];
        project = Screen.Change(project, s => s.Look.Ornaments.Any(o => o.Sprite == id)
            ? s with { Look = s.Look with { Ornaments = [.. s.Look.Ornaments.Select(o => o.Sprite == id ? o with { Sprite = to } : o)] } } : s);
        return (project with
        {
            Sprites = others.Add(to, sprite with { Image = MovedImage(sprite.Image, id, to, others.Values.Select(s => s.Image)) }),
            Settings = project.Settings.Player.Sprite == id ? project.Settings with { Player = project.Settings.Player with { Sprite = to } } : project.Settings,
            Objects = project.Objects.SetItems(project.Objects.Where(o => o.Value.Sprite == id || o.Value.Shot == id)
                .Select(o => KeyValuePair.Create(o.Key, o.Value with { Sprite = Now(o.Value.Sprite)!, Shot = Now(o.Value.Shot) }))),
            Attack = project.Attack?.Sprite == id ? project.Attack with { Sprite = to } : project.Attack,
            Speakers = project.Speakers.SetItems(project.Speakers.Where(s => s.Value.Sprite == id).Select(s => KeyValuePair.Create(s.Key, s.Value with { Sprite = to }))),
        }, to);
    }

    /// <summary>
    /// Gives a set of tiles another name, and tells the rooms that use it. Its own colours, which have the same name, follow it.
    /// Scripts are the user's own files and are left alone; <see cref="ScriptsNaming"/> finds those that have to change.
    /// </summary>
    public static (Project Project, string Id) RenameTileset(Project project, string id, string typed)
    {
        var others = project.Tilesets.Remove(id);
        var set = project.Tilesets[id];
        bool colours = set.Palette == id;
        string to = ProjectEdit.NewId(typed, i => others.ContainsKey(i) || colours && i != id && project.Palettes.ContainsKey(i), "tiles");
        if (to == id) return (project, id);
        project = project with
        {
            Tilesets = others.Add(to, set with { Image = MovedImage(set.Image, id, to, others.Values.Select(s => s.Image)) }),
            Rooms = project.Rooms.SetItems(project.Rooms.Where(r => r.Value.Tileset == id).Select(r => KeyValuePair.Create(r.Key, r.Value with { Tileset = to }))),
        };
        if (!colours) return (project, to);
        project = Screen.Change(project, s => s.Look.Palette == id ? s with { Look = s.Look with { Palette = to } } : s);
        return (project with
        {
            Palettes = project.Palettes.Remove(id).Add(to, project.Palettes[id]),
            Tilesets = project.Tilesets.SetItems(project.Tilesets.Where(t => t.Value.Palette == id).Select(t => KeyValuePair.Create(t.Key, t.Value with { Palette = to }))),
            Sprites = project.Sprites.SetItems(project.Sprites.Where(s => s.Value.Palette == id).Select(s => KeyValuePair.Create(s.Key, s.Value with { Palette = to }))),
        }, to);
    }

    /// <summary>The scripts that name a tile of this set, such as TILE_ANNEX_WATER.</summary>
    public static ImmutableArray<string> ScriptsNaming(Project project, string tileset)
    {
        string start = "TILE_" + string.Concat(tileset.Select(c => char.IsAsciiLetterOrDigit(c) ? char.ToUpperInvariant(c) : '_')) + "_";
        return [.. project.Scripts.Where(s => s.Value.Contains(start, StringComparison.Ordinal)).Select(s => s.Key)];
    }

    /// <summary>The picture's file is called after what it shows, unless the project says otherwise.</summary>
    private static string MovedImage(string image, string from, string to, IEnumerable<string> taken) =>
        image == from + ".png" && !taken.Contains(to + ".png") ? to + ".png" : image;

    /// <summary>Takes a frame out of the sprite and out of its animations.</summary>
    public static Project RemoveFrame(Project project, string id, int index)
    {
        var s = project.Sprites[id];
        if (s.Frames.Length == 1) return project;
        ImmutableArray<Cell> Without(ImmutableArray<Cell> cells)
        {
            ImmutableArray<Cell> left = [.. cells.Where(c => c.Index != index).Select(c => c.Index > index ? c with { Index = c.Index - 1 } : c)];
            return left.IsEmpty ? [new(0)] : left; // an animation may not be empty
        }
        return project.EditSprite(id, _ => s with { Frames = s.Frames.RemoveAt(index), Animations = s.Animations.ToImmutableSortedDictionary(a => a.Key, a => Without(a.Value), StringComparer.Ordinal) });
    }

    /// <summary>What still uses a sprite, in words, or null when it can go.</summary>
    public static string? UserOf(Project project, string sprite) =>
        project.Settings.Player.Sprite == sprite ? "the player" : project.Objects.Values.FirstOrDefault(o => o.Sprite == sprite || o.Shot == sprite)?.Name
        ?? (project.Attack?.Sprite == sprite ? "the player's attack" : null)
        ?? (Screen.All(project).FirstOrDefault(s => s.Screen.Look.Ornaments.Any(o => o.Sprite == sprite)) is { Screen: not null } used ? used.Kind is { } kind ? Screen.Name(kind) : used.Screen.Title : null)
        ?? project.Speakers.Values.FirstOrDefault(s => s.Sprite == sprite)?.Name;
}
