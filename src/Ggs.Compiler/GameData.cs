using System.Collections.Immutable;
using System.Text;
using Ggs.Core;
using Ggs.Core.Sound;

namespace Ggs.Compiler;

public sealed record SoundData(string Id, int Channels);
public sealed record ObjectFrames(string Kind, ImmutableArray<int> Frames, bool Faces = false);

/// <summary>A project converted for one console: everything the generated C needs, before it is written as text.</summary>
public sealed record GameData(
    Target Target, Project Project, BankPlan Banks,
    IReadOnlyList<string> RoomIds, IReadOnlyList<string> TilesetIds,
    IReadOnlyDictionary<string, int> TilesetBytes, int SpriteTiles, ImmutableArray<int> PlayerFrames, ImmutableArray<ObjectFrames> Objects)
{
    /// <summary>Where each tileset's tiles ended up, for events that change a tile.</summary>
    public required IReadOnlyDictionary<string, Cell[]> Mapped { get; init; }
    public ImmutableArray<string> SongIds { get; init; } = [];
    public ImmutableArray<SoundData> Sounds { get; init; } = [];
    /// <summary>The characters the words box needs, starting with the space. Empty if nothing speaks.</summary>
    public string Letters { get; init; } = "";
    /// <summary>The darkest and lightest colours for words. Entry 0 is left out because sprites show through it.</summary>
    internal static (int Dark, int Light) Ink(Palette palette)
    {
        // Chosen from both consoles' colours, so that the words look alike on each.
        int Brightness(int i) => new[] { palette.GameGear[i], palette.MasterSystem[i] }.Sum(c => c.R * 3 + c.G * 6 + c.B);
        var order = Enumerable.Range(1, 15).OrderBy(Brightness).ToList();
        return (order[0], order[^1]);
    }

    /// <summary>Tiles for the large letters of any screen that is drawn over a room with this set.</summary>
    public static int LargeTiles(Project project, string tileset) => project.Screens.Values
        .Where(s => s.Room is { } r && project.Rooms.TryGetValue(r, out var room) && room.Tileset == tileset).Select(s => s.LargeLetters.Count() * 4).DefaultIfEmpty(0).Max();
    public int BackgroundTiles => TilesetBytes.Count == 0 ? 0 : TilesetBytes.Max(t => t.Value / HardwareProfile.BytesPerTile + LargeTiles(Project, t.Key)) + Letters.Length;
    /// <summary>Tiles kept for the counts on screen: a picture and two digits for each, in pairs because sprites are tall.</summary>
    public static int HudTiles(Project project) => (Math.Min(project.Hud.Length, HudItem.Most) + 1) / 2 * 6;
    /// <summary>Everything in the sprites' half of tile memory.</summary>
    public int AllSpriteTiles => SpriteTiles + HudTiles(Project);
    /// <summary>Objects that the game remembers when they are taken or opened, by their number in the whole game.</summary>
    public static int Remembered(Project project) => project.Rooms.Values.Any(r => r.Objects.Any(o => project.Objects.TryGetValue(o.Kind, out var k) && k.IsRemembered)) ? project.Rooms.Values.Sum(r => r.Objects.Length) : 0;

    /// <summary>A tile as the console's screen map holds it.</summary>
    public ushort MapEntry(string tileset, Cell cell)
    {
        var tile = Mapped[tileset][cell.Index];
        return TileConverter.MapEntry(new(tile.Index, tile.FlipX ^ cell.FlipX, tile.FlipY ^ cell.FlipY));
    }

    /// <summary>What scripts call a tile.</summary>
    public static string TileName(string tileset, string tile) => Shout($"TILE_{tileset}_{tile}");
    /// <summary>A name in capitals, with anything C cannot take turned into underscores.</summary>
    public static string Shout(string name) => string.Concat(name.Select(c => char.IsAsciiLetterOrDigit(c) ? char.ToUpperInvariant(c) : '_'));

    public static GameData Convert(Project project, Target target, bool measureOnly = false)
    {
        var blocks = new List<DataBlock>();
        var roomIds = project.Rooms.Keys.ToList();
        // Only tilesets that a room uses are worth their space.
        var tilesetIds = project.Rooms.Values.Select(r => r.Tileset).Distinct().Order(StringComparer.Ordinal).ToList();
        var mapped = new Dictionary<string, Cell[]>();
        var sizes = new Dictionary<string, int>();
        string letters = LettersFor(project);

        foreach (string id in tilesetIds)
        {
            var pool = new TilePool(matchFlips: true);
            pool.Add([.. new byte[64]]); // tile 0 is blank: it fills the screen outside the room
            var used = project.Rooms.Values.Where(r => r.Tileset == id).SelectMany(r => r.Tiles).Select(c => c.Index).ToHashSet();
            var tiles = project.Tilesets[id].Tiles;
            foreach (var sheet in project.Events.Values)
                if (sheet.Room is not null && project.Rooms[sheet.Room].Tileset == id)
                    used.UnionWith(sheet.Rules.SelectMany(r => r.Then).Where(p => p.Is == "set-tile").Select(p => ProjectStore.FindTile(project.Tilesets[id], p["tile"])!.Value.Index));
            // Tiles that scripts name, such as TILE_ANNEX_WATER.
            for (int i = 0; i < tiles.Length; i++)
                if (tiles[i].Name is { } name && TileName(id, name) is var macro && project.Scripts.Values.Any(text => System.Text.RegularExpressions.Regex.IsMatch(text, $@"\b{macro}\b"))) used.Add(i);
            mapped[id] = [.. tiles.Select((t, i) => used.Contains(i) ? pool.Add(t.Pixels) : default)];
            if (!measureOnly && pool.Tiles.Count + letters.Length + LargeTiles(project, id) > HardwareProfile.BackgroundTiles)
                throw new ProjectException(new(Severity.Error, "GGS220",
                    $"Tileset \"{id}\" uses {pool.Tiles.Count} different tiles{(letters.Length > 0 ? $" and the game's words need {letters.Length} letters" : "")}{(LargeTiles(project, id) is > 0 and var large ? $", with {large} for large ones" : "")}; at most {HardwareProfile.BackgroundTiles} fit beside the sprites.",
                    $"tiles/{id}.json", Fix: "Reuse tiles, or move some rooms to another tileset."));
            var bytes = pool.ToBytes();
            sizes[id] = bytes.Length;
            blocks.Add(new($"tiles_{C(id)}", $"Tileset \"{id}\"", bytes, [($"tiles_{C(id)}", "unsigned char", 0)]));
        }

        foreach (string id in roomIds)
        {
            var room = project.Rooms[id];
            var cells = mapped[room.Tileset];
            var bytes = new List<byte>();
            foreach (var cell in room.Tiles)
            {
                var tile = cells[cell.Index]; // may itself be a mirror image of an earlier tile
                ushort entry = TileConverter.MapEntry(new(tile.Index, tile.FlipX ^ cell.FlipX, tile.FlipY ^ cell.FlipY));
                bytes.Add((byte)entry);
                bytes.Add((byte)(entry >> 8));
            }
            int solidAt = bytes.Count;
            var set = project.Tilesets[room.Tileset];
            for (int y = 0; y < room.Height; y++)
                for (int x = 0; x < room.Width; x++) bytes.Add(room.IsSolid(x, y, set) ? (byte)1 : (byte)0);
            blocks.Add(new($"room_{C(id)}", $"Room \"{id}\"", [.. bytes],
                [($"map_{C(id)}", "unsigned int", 0), ($"solid_{C(id)}", "unsigned char", solidAt)]));
        }

        // Only kinds that a room uses are worth their space.
        var (spriteBytes, frames, objects) = ConvertSprites(measureOnly, project, KindsIn(project));
        blocks.Add(new("sprites", "Sprites", spriteBytes, [("ggs_sprite_tiles", "unsigned char", 0)]));
        var songs = Used(project, "SONG_", project.Songs.Keys, "play-music", "song", project.Rooms.Values.Select(r => r.Music).Concat(project.Screens.Values.Select(x => x.Music)));
        var sounds = Used(project, "SOUND_", project.Sounds.Keys, "play-sound", "sound", KindsIn(project).Where(project.Objects.ContainsKey).Select(k => project.Objects[k]).Where(k => k.Touch != TouchAction.None).Select(k => k.Sound));
        foreach (string id in songs) blocks.Add(new($"song_{C(id)}", $"Music \"{id}\"", Tune.Of(project.Songs[id]).Bytes, [($"song_{C(id)}", "unsigned char", 0)]));
        foreach (string id in sounds) blocks.Add(new($"sound_{C(id)}", $"Sound \"{id}\"", Tune.Of(project.Sounds[id]).Bytes, [($"sound_{C(id)}", "unsigned char", 0)]));
        return new(target, project, BankAllocator.Plan(blocks), roomIds, tilesetIds, sizes, spriteBytes.Length / HardwareProfile.BytesPerTile, frames, objects) { Mapped = mapped, Letters = letters, SongIds = songs, Sounds = [.. sounds.Select(s => new SoundData(s, Tune.Of(project.Sounds[s]).Channels))] };
    }

    /// <summary>The kinds of object that a room holds, or that a script names, such as KIND_CRATE.</summary>
    public static IEnumerable<string> KindsIn(Project project) => project.Rooms.Values.SelectMany(r => r.Objects).Select(o => o.Kind)
        .Concat(project.Events.Values.SelectMany(e => e.Rules).Where(r => r.When.Is == "player-touches-any").Select(r => r.When["kind"]))
        .Concat(project.Objects.Keys.Where(id => project.Scripts.Values.Any(text => System.Text.RegularExpressions.Regex.IsMatch(text, $@"\b{KindName(id)}\b")))).Distinct().Order(StringComparer.Ordinal);
    public static string KindName(string kind) => Shout($"KIND_{kind}");

    /// <summary>The music and sounds that a room, an event or a script plays. Others take no space.</summary>
    private static ImmutableArray<string> Used(Project project, string prefix, IEnumerable<string> ids, string action, string field, IEnumerable<string?> more)
    {
        var named = project.Events.Values.SelectMany(e => e.Rules).SelectMany(r => r.Then).Where(p => p.Is == action).Select(p => p[field]).Concat(more).ToHashSet();
        string scripts = string.Join('\n', project.Scripts.Values);
        return [.. ids.Where(id => named.Contains(id) || scripts.Contains(prefix + C(id).ToUpperInvariant(), StringComparison.Ordinal))];
    }

    /// <summary>Kept for as long as the song is, because it takes a moment and is needed after every edit.</summary>
    private sealed record Tune(byte[] Bytes, int Channels)
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Tune> Known = [];
        public static Tune Of(Song song) => Known.GetValue(song, _ => new(PsgCode.Encode(song.Play()), 15));
        public static Tune Of(SoundEffect sound) => Known.GetValue(sound, _ => { var s = sound.Play(); return new(PsgCode.Encode(s, s.Channels), s.Channels); });
    }

    /// <summary>Every letter that the game's words need, each of which takes up a background tile.</summary>
    public static string LettersFor(Project project)
    {
        // A script can say anything, so it gets every letter.
        if (project.Scripts.Values.Any(s => s.Contains("ggs_say", StringComparison.Ordinal))) return new([.. Enumerable.Range(' ', 95).Select(c => (char)c)]);
        var said = project.Events.Values.SelectMany(e => e.Rules).SelectMany(r => r.Then).Where(p => p.Is == "say").SelectMany(p => p["text"]).Concat(project.Screens.Values.SelectMany(s => s.Letters)).Where(c => c is > ' ' and <= '~').Distinct().Order().ToArray();
        return said.Length == 0 ? "" : " " + new string(said);
    }

    /// <summary>
    /// Every sprite the game uses, as one block. The player has two frames for each of down, up,
    /// left and right. The hardware cannot mirror sprites, so mirrored frames are stored.
    /// </summary>
    private static (byte[] Bytes, ImmutableArray<int> Player, ImmutableArray<ObjectFrames> Objects) ConvertSprites(bool measureOnly, Project project, IEnumerable<string> kinds)
    {
        var known = new Dictionary<(string Sprite, Cell Cell), int>();
        var bytes = new List<byte>();
        int Frame(string id, Cell cell)
        {
            if (known.TryGetValue((id, cell), out int index)) return index;
            known[(id, cell)] = index = known.Count;
            var sprite = project.Sprites[id];
            var pixels = TileConverter.Flip(sprite.Frames[cell.Index], sprite.FrameWidth, cell.FlipX, cell.FlipY);
            // Tall sprites use pairs of tiles, one above the other, so store column by column.
            for (int column = 0; column < sprite.FrameWidth; column += 8)
                for (int row = 0; row < sprite.FrameHeight; row += 8)
                {
                    var tile = new byte[64];
                    for (int p = 0; p < 64; p++) tile[p] = pixels[(row + p / 8) * sprite.FrameWidth + column + p % 8];
                    bytes.AddRange(TileConverter.ToPlanar(tile));
                }
            return index;
        }

        string who = project.Settings.Player.Sprite;
        var player = Validator.PlayerAnimations.SelectMany(name => Enumerable.Range(0, 2).Select(i => project.Sprites[who].Animations[name] is var steps ? steps[i % steps.Length] : default))
            .Select(c => Frame(who, c)).ToImmutableArray();
        var objects = kinds.Select(id =>
        {
            string look = project.Objects[id].Sprite;
            var animations = project.Sprites[look].Animations;
            if (project.Objects[id].Moves != Movement.None && ObjectKind.Faces(project.Sprites[look]))
                return new ObjectFrames(id, [.. Validator.PlayerAnimations.SelectMany(name => Enumerable.Range(0, 2).Select(i => Frame(look, animations[name][i % animations[name].Length])))], true);
            return new ObjectFrames(id, [.. (animations.GetValueOrDefault("idle") is { IsDefaultOrEmpty: false } idle ? idle : animations.Values.First()).Select(c => Frame(look, c))]);
        }).ToImmutableArray();
        int tiles = bytes.Count / HardwareProfile.BytesPerTile;
        if (!measureOnly && tiles + HudTiles(project) > HardwareProfile.SpriteTiles)
            throw new ProjectException(new(Severity.Error, "GGS221", $"The sprites use {tiles + HudTiles(project)} tiles; at most {HardwareProfile.SpriteTiles} fit.", Fix: "Remove some animation frames, or use one sprite for several objects."));
        return ([.. bytes], player, objects);
    }

    /// <summary>Identifiers only hold a-z, 0-9 and hyphens, so this cannot make two names collide.</summary>
    public static string C(string id) => id.Replace('-', '_');
}

/// <summary>Writes the game data as C that a person can read.</summary>
public static class CodeGenerator
{
    internal const string Banner = "/* Generated by GGS. Changes here are lost on the next build. */\n";

    public static SortedDictionary<string, string> Generate(GameData data)
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["ggs_data.h"] = Header(data), ["ggs_data.c"] = Tables(data) };
        files["ggs_events.c"] = EventCode.Generate(data);
        // The marker makes compiler messages name the user's own file and line.
        foreach (var (id, script) in data.Project.Scripts) files[$"script_{id}.c"] = $"#line 1 \"scripts/{id}.c\"\n{script}\n";
        foreach (var (number, blocks) in data.Banks.Banks) files[$"ggs_bank{number}.c"] = Bank(number, blocks);
        return files;
    }

    private static string Header(GameData d)
    {
        var s = new StringBuilder(Banner);
        s.Append("#ifndef GGS_DATA_H\n#define GGS_DATA_H\n#include \"ggs_engine.h\"\n\n");
        for (int i = 0; i < d.RoomIds.Count; i++) s.Append($"#define ROOM_{GameData.C(d.RoomIds[i]).ToUpperInvariant()} {i}\n");
        var start = d.Project.Settings.Player;
        s.Append($"\n#define ggs_start_room ROOM_{GameData.C(start.Room).ToUpperInvariant()}\n#define ggs_start_x {start.X}\n#define ggs_start_y {start.Y}\n");
        s.Append($"#define ggs_sprite_bank {d.Banks.BankOf["sprites"]}\n#define ggs_sprite_tile_bytes {d.SpriteTiles * HardwareProfile.BytesPerTile}\n\n");
        for (int i = 0; i < d.Project.Variables.Length; i++) s.Append($"#define VAR_{GameData.C(d.Project.Variables[i].Name).ToUpperInvariant()} ggs_vars[{i}]\n");
        s.Append($"#define ggs_var_count {Math.Max(1, d.Project.Variables.Length)}\nextern const unsigned char ggs_var_starts[];\n\n");
        var p = d.Project;
        var kinds = d.Objects.Select(o => p.Objects[o.Kind]).ToList();
        s.Append($"/* What this game uses, so that the engine leaves out the rest. */\n#define ggs_has_movers {(kinds.Any(k => k.Moves != Movement.None) ? 1 : 0)}\n#define ggs_has_touch {(kinds.Any(k => k.Touch != TouchAction.None) ? 1 : 0)}\n");
        s.Append($"#define ggs_has_health {(p.Health is null ? 0 : 1)}\n");
        if (p.Health is { } health) s.Append($"#define ggs_health VAR_{GameData.C(health).ToUpperInvariant()}\n#define ggs_health_var {p.Variables.ToList().FindIndex(v => v.Name == health)}\n#define ggs_health_full {p.Variables.First(v => v.Name == health).Start}\n");
        s.Append($"#define ggs_hud_count {p.Hud.Length}\nextern const unsigned char ggs_hud_total;\nextern const ggs_hud_item ggs_hud[];\nextern const unsigned char ggs_hud_tiles[];\n");
        s.Append($"#define ggs_screen_count {p.Screens.Count}\nextern const ggs_screen ggs_screens[];\n");
        foreach (var (kind, macro) in new[] { (ScreenKind.Title, "GGS_TITLE"), (ScreenKind.GameOver, "GGS_GAME_OVER"), (ScreenKind.Ending, "GGS_ENDING") })
            s.Append($"#define {macro} {(p.Screens.ContainsKey(kind) ? p.Screens.Keys.ToList().IndexOf(kind).ToString() : "GGS_NO_SCREEN")}\n");
        s.Append($"#define ggs_gone_count {(GameData.Remembered(p) + 7) / 8}   /* bytes, with a bit for each object */\n\n");
        foreach (var (name, index) in ObjectNames(d)) s.Append($"#define {name} {index}\n");
        for (int i = 0; i < d.Objects.Length; i++) s.Append($"#define {GameData.KindName(d.Objects[i].Kind)} {i}\n");
        foreach (var (name, value) in Unique(d.RoomIds.SelectMany(id => d.Project.Rooms[id].Triggers.Select(t => ($"AREA_{id}_{t.Name}", $"{t.X}, {t.Y}, {t.Width}, {t.Height}"))))) s.Append($"#define {name} {value}\n");
        foreach (var (name, value) in Unique(d.TilesetIds.SelectMany(id => d.Project.Tilesets[id].Tiles.Select((t, i) => (t.Name, Index: i)).Where(t => t.Name is not null)
            .Select(t => (GameData.TileName(id, t.Name!), $"0x{d.MapEntry(id, new(t.Index)):X4}"))))) s.Append($"#define {name} {value}\n");
        for (int i = 0; i < d.SongIds.Length; i++) s.Append($"#define SONG_{GameData.C(d.SongIds[i]).ToUpperInvariant()} {i}\n");
        for (int i = 0; i < d.Sounds.Length; i++) s.Append($"#define SOUND_{GameData.C(d.Sounds[i].Id).ToUpperInvariant()} {i}\n");
        s.Append($"#define ggs_has_sound {(d.SongIds.IsEmpty && d.Sounds.IsEmpty ? 0 : 1)}\nextern const ggs_song ggs_songs[];\nextern const ggs_sound ggs_sounds[];\n");
        if (d.SongIds.IsEmpty && d.Sounds.IsEmpty) s.Append("#define ggs_stop_music()\n");
        // A save only fits the game it was made by: the same rooms and variables, in the same order.
        string shape = string.Join(',', d.RoomIds) + '|' + string.Join(',', d.Project.Variables.Select(v => v.Name))
            + (GameData.Remembered(d.Project) is > 0 and var remembered ? $"|{remembered}" : "");
        s.Append($"#define ggs_saves {(d.Project.Saves ? 1 : 0)}\n#define ggs_save_mark 0x{shape.Aggregate(0x1505u, (h, c) => h * 33 + c) & 0xFFFF | 1:X4}\n");
        s.Append($"\n#define ggs_letter_count {d.Letters.Length}\nextern const unsigned char ggs_letters[];\n");
        s.Append("extern const ggs_room ggs_rooms[];\nextern const ggs_tileset ggs_tilesets[];\n");
        s.Append("extern const unsigned char ggs_sprite_tiles[];\nextern const ggs_object_kind ggs_object_kinds[];\nextern const unsigned char ggs_object_frames[];\nextern const unsigned char ggs_player_frames[8];\nextern const unsigned char ggs_player_palette[];\n\n#endif\n");
        return s.ToString();
    }

    /// <summary>Names for scripts, such as OBJECT_PORCH_CRATE_1. Names that would clash after tidying are left out.</summary>
    private static IEnumerable<(string Name, int Value)> ObjectNames(GameData d) =>
        Unique(d.RoomIds.SelectMany(id => d.Project.Rooms[id].Objects.Select((o, i) => ($"OBJECT_{id}_{o.Name}", i))));

    private static IEnumerable<(string Name, T Value)> Unique<T>(IEnumerable<(string Name, T Value)> names) =>
        names.Select(n => (Name: GameData.Shout(n.Name), n.Value))
            .GroupBy(n => n.Name).Where(g => g.Count() == 1).Select(g => g.First());

    private static string Tables(GameData d)
    {
        var s = new StringBuilder(Banner);
        s.Append("#include \"ggs_data.h\"\n\n");
        var settings = d.Project.Settings;
        s.Append($"const char ggs_meta_name[] = {Text(settings.Name)};\nconst char ggs_meta_author[] = {Text(settings.Author)};\n\n");
        var hw = HardwareProfile.For(d.Target);
        s.Append($"const unsigned char ggs_var_starts[] = {{ {(d.Project.Variables.IsEmpty ? "0" : string.Join(", ", d.Project.Variables.Select(v => v.Start)))} }};\n");
        s.Append($"/* The letters used by the game's words, so that no others take up space. */\nconst unsigned char ggs_letters[] = {{ {(d.Letters.Length == 0 ? "0" : string.Join(", ", d.Letters.Select(c => (int)c)))} }};\n\n");

        void PaletteTable(string name, IEnumerable<Rgb> colours) =>
            s.Append($"const unsigned char {name}[] = {{ {string.Join(", ", colours.SelectMany(c => hw.Encode(c)).Select(b => $"0x{b:X2}"))} }};\n");

        foreach (string id in d.TilesetIds)
        {
            PaletteTable($"palette_{GameData.C(id)}", d.Project.Palettes[d.Project.Tilesets[id].Palette].For(d.Target));
            s.Append($"extern const unsigned char tiles_{GameData.C(id)}[];\n");
        }
        // Sprites never show their entry 0, but the area outside the picture does, so match the first room.
        var backdrop = d.Project.Palettes[d.Project.Tilesets[d.Project.Rooms[settings.Player.Room].Tileset].Palette].For(d.Target)[0];
        var sprite = d.Project.Palettes[d.Project.Sprites[settings.Player.Sprite].Palette].For(d.Target);
        PaletteTable("ggs_player_palette", sprite.SetItem(0, backdrop));
        s.Append($"\n/* Two frames each: down, up, left, right. */\nconst unsigned char ggs_player_frames[8] = {{ {string.Join(", ", d.PlayerFrames)} }};\n");

        // C does not allow empty tables, so a game without objects gets one unused entry.
        s.Append("\nconst ggs_object_kind ggs_object_kinds[] = {\n");
        int first = 0;
        foreach (var o in d.Objects)
        {
            var kind = d.Project.Objects[o.Kind];
            s.Append($"  {{ {(kind.Pushable ? "GGS_SOLID | GGS_PUSHABLE" : kind.Solid ? "GGS_SOLID" : "0")}{(o.Faces ? " | GGS_FACES" : "")}, {first}, {o.Frames.Length}, GGS_MOVES_{kind.Moves.ToString().ToUpperInvariant()}, {kind.Pace switch { Pace.Slow => 3, Pace.Normal => 1, _ => 0 }}, {kind.Sight}, GGS_TOUCH_{kind.Touch.ToString().ToUpperInvariant()}, {Counter(kind)}, {kind.Amount}, {Sound(kind)}, {(kind.IsRemembered ? 1 : 0)} }}, /* {o.Kind} */\n");
            first += o.Frames.Length;
        }
        if (d.Objects.IsEmpty) s.Append("  { 0 }\n");
        s.Append($"}};\nconst unsigned char ggs_object_frames[] = {{ {(first == 0 ? "0" : string.Join(", ", d.Objects.SelectMany(o => o.Frames)))} }};\n");

        s.Append("\nconst ggs_tileset ggs_tilesets[] = {\n");
        foreach (string id in d.TilesetIds)
        {
            var ink = GameData.Ink(d.Project.Palettes[d.Project.Tilesets[id].Palette]);
            s.Append($"  {{ {d.Banks.BankOf[$"tiles_{GameData.C(id)}"]}, tiles_{GameData.C(id)}, {d.TilesetBytes[id]}, palette_{GameData.C(id)}, {ink.Dark}, {ink.Light} }}, /* {id} */\n");
        }
        s.Append("};\n");

        var kinds = d.Objects.Select(o => o.Kind).ToList();
        foreach (string id in d.RoomIds)
        {
            string c = GameData.C(id);
            var room = d.Project.Rooms[id];
            s.Append($"\n/* Room \"{id}\" */\nextern const unsigned int map_{c}[];\nextern const unsigned char solid_{c}[];\n");
            if (!room.Objects.IsEmpty)
            {
                bool Walks(PlacedObject o) => d.Project.Objects[o.Kind].Moves == Movement.Path && !o.Path.IsEmpty;
                for (int i = 0; i < room.Objects.Length; i++)
                    if (Walks(room.Objects[i])) s.Append($"static const unsigned char path_{c}_{i}[] = {{ {string.Join(", ", room.Objects[i].Path.Select(p => $"{p.X}, {p.Y}"))} }};\n");
                s.Append($"static const ggs_placed objects_{c}[] = {{\n");
                for (int i = 0; i < room.Objects.Length; i++)
                    if (room.Objects[i] is var o) s.Append($"  {{ {kinds.IndexOf(o.Kind)}, {o.X}, {o.Y}, {(Walks(o) ? $"{o.Path.Length}, path_{c}_{i}" : "0, 0")} }}, /* {o.Kind} */\n");
                s.Append("};\n");
            }
            if (room.Exits.IsEmpty) continue;
            s.Append($"static const ggs_exit exits_{c}[] = {{\n");
            foreach (var e in room.Exits) s.Append($"  {{ {e.X}, {e.Y}, {e.Width}, {e.Height}, ROOM_{GameData.C(e.To).ToUpperInvariant()}, {e.ToX}, {e.ToY} }},\n");
            s.Append("};\n");
        }
        s.Append('\n');
        foreach (string id in d.SongIds) s.Append($"extern const unsigned char song_{GameData.C(id)}[];\n");
        foreach (var e in d.Sounds) s.Append($"extern const unsigned char sound_{GameData.C(e.Id)}[];\n");
        s.Append("const ggs_song ggs_songs[] = {\n");
        foreach (string id in d.SongIds) s.Append($"  {{ {d.Banks.BankOf[$"song_{GameData.C(id)}"]}, song_{GameData.C(id)}, {(d.Project.Songs[id].LoopTo is null ? 0 : 1)} }}, /* {id} */\n");
        if (d.SongIds.IsEmpty) s.Append("  { 0, 0, 0 }\n");
        s.Append("};\nconst ggs_sound ggs_sounds[] = {\n");
        // PSGlib numbers the channels in its own order.
        foreach (var e in d.Sounds) s.Append($"  {{ {d.Banks.BankOf[$"sound_{GameData.C(e.Id)}"]}, sound_{GameData.C(e.Id)}, 0x{(e.Channels << 2 | e.Channels >> 2) & 15:X2} }}, /* {e.Id} */\n");
        if (d.Sounds.IsEmpty) s.Append("  { 0, 0, 0 }\n");
        s.Append("};\n");
        Interface(s, d);
        s.Append("\nconst ggs_room ggs_rooms[] = {\n");
        int before = 0;
        foreach (string id in d.RoomIds)
        {
            string c = GameData.C(id);
            var room = d.Project.Rooms[id];
            s.Append($"  {{ {room.Width}, {room.Height}, {((List<string>)d.TilesetIds).IndexOf(room.Tileset)}, {d.Banks.BankOf[$"room_{c}"]}, map_{c}, solid_{c}, {room.Exits.Length}, {(room.Exits.IsEmpty ? "0" : $"exits_{c}")}, {room.Objects.Length}, {(room.Objects.IsEmpty ? "0" : $"objects_{c}")}, {(room.Music is null ? "GGS_KEEP_MUSIC" : room.Music == Room.Silence ? "GGS_SILENCE" : $"SONG_{GameData.C(room.Music).ToUpperInvariant()}")}, {before}, {(Budget.SpritesOnALine(d.Project, room, d.Target, tens: true) > HardwareProfile.SpritesPerLine ? 1 : 0)} }}, /* {id} */\n");
            before += room.Objects.Length;
        }
        return s.Append("};\n").ToString();

        string Counter(ObjectKind k) => k.Touch == TouchAction.Hurt ? "ggs_health_var" : k.Touch == TouchAction.None ? "0" : d.Project.Variables.ToList().FindIndex(v => v.Name == k.Counter).ToString();
        string Sound(ObjectKind k) => k.Touch != TouchAction.None && k.Sound is { } id ? $"SOUND_{GameData.C(id).ToUpperInvariant()}" : "GGS_NO_SOUND";
    }

    /// <summary>The counts on screen, and the screens around the game.</summary>
    private static void Interface(StringBuilder s, GameData d)
    {
        var p = d.Project;
        s.Append($"\nconst unsigned char ggs_hud_total = {p.Hud.Length};\nconst ggs_hud_item ggs_hud[] = {{\n");
        var icons = p.Hud.Select(h => h.Icon).Distinct().ToList();
        foreach (var h in p.Hud) s.Append($"  {{ {p.Variables.ToList().FindIndex(v => v.Name == h.Variable)}, {11 + icons.IndexOf(h.Icon)} }}, /* {h.Variable} */\n");
        if (p.Hud.IsEmpty) s.Append("  { 0, 0 }\n");
        s.Append("};\n/* The digits 0 to 9, a blank, and the small pictures. */\nconst unsigned char ggs_hud_tiles[] = {");
        if (p.Hud.IsEmpty) s.Append(" 0 ");
        else
        {
            var look = p.Palettes[p.Sprites[p.Settings.Player.Sprite].Palette];
            var tiles = Enumerable.Range(0, 11).Select(n => HudArt.Digit(n, look)).Concat(icons.Select(i => HudArt.Icon(i, look)));
            foreach (var tile in tiles) s.Append("\n  ").Append(string.Join(' ', TileConverter.ToPlanar(tile).Select(b => $"0x{b:X2},")));
            s.Append('\n');
        }
        s.Append("};\n\nconst ggs_screen ggs_screens[] = {\n");
        foreach (var (kind, x) in p.Screens)
        {
            string Lines(IEnumerable<string> lines, int count) => string.Join(", ", lines.Select(Text).Concat(Enumerable.Repeat("0", count)).Take(count));
            string music = x.Music is null ? "GGS_KEEP_MUSIC" : x.Music == Room.Silence ? "GGS_SILENCE" : $"SONG_{GameData.C(x.Music).ToUpperInvariant()}";
            s.Append($"  {{ ROOM_{GameData.C(x.Room ?? p.Settings.Player.Room).ToUpperInvariant()}, {(x.Room is null ? 1 : 0)}, {music}, {{ {Lines(x.HeadingText, 2)} }}, {{ {Lines(x.WordsText, 3)} }}, {{ {Lines(kind == ScreenKind.Ending ? [] : x.Choices, 2)} }} }}, /* {kind} */\n");
        }
        if (p.Screens.IsEmpty) s.Append("  { 0 }\n");
        s.Append("};\n");
    }

    private static string Bank(int number, IReadOnlyList<DataBlock> blocks)
    {
        var s = new StringBuilder(Banner);
        s.Append($"/* Bank {number}: {blocks.Sum(b => b.Bytes.Length):N0} of 16,384 bytes. */\n");
        foreach (var block in blocks)
        {
            s.Append($"\n/* {block.Comment} */\n");
            for (int i = 0; i < block.Symbols.Count; i++)
            {
                var (symbol, type, offset) = block.Symbols[i];
                int end = i + 1 < block.Symbols.Count ? block.Symbols[i + 1].Offset : block.Bytes.Length;
                s.Append($"const {type} {symbol}[] = {{");
                int unit = type == "unsigned int" ? 2 : 1;
                for (int at = offset, n = 0; at < end; at += unit, n++)
                    s.Append(n % 16 == 0 ? "\n  " : " ").Append(unit == 2 ? $"0x{block.Bytes[at + 1]:X2}{block.Bytes[at]:X2}," : $"0x{block.Bytes[at]:X2},");
                s.Append("\n};\n");
            }
        }
        return s.ToString();
    }

    /// <summary>A C string that is safe for any text: everything unusual becomes a three-digit octal escape of its UTF-8 bytes.</summary>
    internal static string Text(string text)
    {
        var s = new StringBuilder("\"");
        foreach (byte b in Encoding.UTF8.GetBytes(text))
            if (b is < 0x20 or > 0x7E or (byte)'"' or (byte)'\\' or (byte)'?') s.Append('\\').Append(System.Convert.ToString(b, 8).PadLeft(3, '0'));
            else s.Append((char)b);
        return s.Append('"').ToString();
    }
}
