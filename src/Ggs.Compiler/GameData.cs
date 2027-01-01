using System.Collections.Immutable;
using System.Text;
using Ggs.Core;
using Ggs.Core.Sound;

namespace Ggs.Compiler;

/// <param name="Slot">Its place among the background tiles.</param>
/// <param name="Offset">Where its first picture is in the data of its set.</param>
public sealed record MovingTile(int Slot, int Frames, Pace Pace, int Offset);
public sealed record SoundData(string Id, int Channels);
public sealed record ObjectFrames(string Kind, ImmutableArray<int> Frames, bool Faces = false, int Shot = -1);

/// <summary>A project converted for one console: everything the generated C needs, before it is written as text.</summary>
public sealed record GameData(
    Target Target, Project Project, BankPlan Banks,
    IReadOnlyList<string> RoomIds, IReadOnlyList<string> TilesetIds,
    IReadOnlyDictionary<string, int> TilesetBytes, SpritePlan Sprites, ImmutableArray<ObjectFrames> Objects)
{
    /// <summary>Where each tileset's tiles ended up, for events that change a tile.</summary>
    public required IReadOnlyDictionary<string, Cell[]> Mapped { get; init; }
    /// <summary>The tiles of each set whose pictures change, for the sets that have any.</summary>
    public IReadOnlyDictionary<string, List<MovingTile>> Moving { get; init; } = new Dictionary<string, List<MovingTile>>();
    public required RestPlan Rests { get; init; }
    public ImmutableArray<string> SongIds { get; init; } = [];
    public ImmutableArray<SoundData> Sounds { get; init; } = [];
    /// <summary>The characters the words box needs, starting with the space. Empty if nothing speaks.</summary>
    public string Letters { get; init; } = "";
    /// <summary>Everything that events say, once each. It is kept with the pictures and music, because the first 32 KB are for code.</summary>
    public IReadOnlyList<string> Said { get; init; } = [];
    private static IEnumerable<string> SaidIn(Project project) => project.Events.Values.SelectMany(e => e.Rules).SelectMany(r => r.Then).Where(p => p.Is is "say" or "ask")
        .SelectMany(p => p.Is == "ask" ? new[] { p["text"], Answers(p) } : [p["text"]]).Distinct();
    /// <summary>The answers to a question, as the engine wants them.</summary>
    internal static string Answers(EventPart ask) => string.Join('\n', EventCatalogue.Answers(ask));
    /// <summary>C that brings something said within reach of the engine.</summary>
    internal string Fetch(string text, bool answers = false) => ((List<string>)Said).IndexOf(text) is var i ? $"{(answers ? "ggs_fetch_answers" : "ggs_fetch")}({Banks.BankOf[$"said_{i}"]}, said_{i})" : "";
    /// <summary>The darkest and lightest colours for words. Entry 0 is left out because sprites show through it.</summary>
    internal static (int Dark, int Light) Ink(Project project, string tileset) => project.Tilesets[tileset].Ink ?? Ink(project.Palettes[project.Tilesets[tileset].Palette]);
    internal static (int Dark, int Light) Ink(Palette palette)
    {
        // Chosen from both consoles' colours, so that the words look alike on each.
        int Brightness(int i) => new[] { palette.GameGear[i], palette.MasterSystem[i] }.Sum(c => c.R * 3 + c.G * 6 + c.B);
        var order = Enumerable.Range(1, 15).OrderBy(Brightness).ToList();
        return (order[0], order[^1]);
    }

    /// <summary>Tiles for the large letters of any screen that is drawn over a room with this set.</summary>
    public static int LargeTiles(Project project, string tileset) => Screen.All(project).Select(s => s.Screen)
        .Where(s => s.Room is { } r && project.Rooms.TryGetValue(r, out var room) && room.Tileset == tileset).Select(s => s.LargeLetters.Count() * 4).DefaultIfEmpty(0).Max();
    /// <summary>Tiles kept below the letters: for large ones on a screen, or for a portrait during play. They are never there together.</summary>
    public static int SpareTiles(Project project, string tileset) => Math.Max(LargeTiles(project, tileset), !ScreenStage.IsStage(tileset) && Portraits(project).Any() ? PortraitTiles : 0);
    public const int PortraitTiles = 4;
    /// <summary>The people who have a portrait, in the order their pictures are stored.</summary>
    public static IEnumerable<string> Portraits(Project project) => project.Speakers.Where(s => s.Value.Sprite is not null).Select(s => s.Key);
    public int BackgroundTiles => TilesetBytes.Count == 0 ? 0 : TilesetBytes.Max(t => t.Value / HardwareProfile.BytesPerTile + SpareTiles(Project, t.Key)) + Letters.Length;
    /// <summary>Tiles kept for the counts on screen: a picture and two digits for each, in pairs because sprites are tall.</summary>
    public static int HudTiles(Project project) => (Math.Min(project.Hud.Length, HudItem.Most) + 1) / 2 * 6;
    /// <summary>The most of the sprites' half of tile memory that a room needs.</summary>
    public int SpriteTiles => Sprites.Slots * SpritePlan.TilesEach;
    /// <summary>The same, with the counts on screen.</summary>
    public int AllSpriteTiles => SpriteTiles + HudTiles(Project);
    /// <summary>Objects that the game remembers when they are taken or opened, by their number in the whole game.</summary>
    public static int Remembered(Project project) => project.Rooms.Values.Any(r => r.Objects.Any(o => project.Objects.TryGetValue(o.Kind, out var k) && k.CanBeGone)) ? RememberedRooms(project)
        // A screen over a long level shows only some of its things, so those have places of their own that are never marked.
        + (project.Rooms.Keys.Any(id => StageOfLong(project, id)) ? Validator.ObjectsPerRoom : 0) : 0;
    internal static int RememberedRooms(Project project) => project.Rooms.Where(r => !ScreenStage.IsStage(r.Key)).Sum(r => r.Value.Objects.Length);
    internal static bool StageOfLong(Project project, string id) => ScreenStage.IsStage(id) && ScreenStage.Behind(project, id) is { } behind && project.Rooms.TryGetValue(behind, out var room) && room.IsLong;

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
        project = ScreenStage.Set(project, target);
        var blocks = new List<DataBlock>();
        // The rooms made for screens come last, so that the others keep their numbers.
        var roomIds = project.Rooms.Keys.OrderBy(ScreenStage.IsStage).ToList();
        // Only tilesets that a room uses are worth their space.
        var tilesetIds = project.Rooms.Values.Select(r => r.Tileset).Distinct().Order(StringComparer.Ordinal).ToList();
        var mapped = new Dictionary<string, Cell[]>();
        var sizes = new Dictionary<string, int>();
        var moving = new Dictionary<string, List<MovingTile>>();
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
            mapped[id] = [.. tiles.Select((t, i) => !used.Contains(i) ? default : t.Frames > 1 ? pool.AddApart(t.Pixels) : pool.Add(t.Pixels))];
            var moves = tiles.Index().Where(t => t.Item.Frames > 1 && used.Contains(t.Index)).ToList();
            if (moves.Count > 0)
            {
                var pictures = new List<byte>();
                var table = new List<MovingTile>();
                foreach (var (i, t) in moves)
                {
                    table.Add(new(mapped[id][i].Index, t.Frames, t.Pace, pictures.Count));
                    foreach (var picture in tiles.Skip(i).Take(t.Frames)) pictures.AddRange(TileConverter.ToPlanar(picture.Pixels.AsSpan()));
                }
                moving[id] = table;
                blocks.Add(new($"moving_{C(id)}", $"Moving tiles of \"{id}\"", [.. pictures], [($"moving_{C(id)}", "unsigned char", 0)]));
            }
            if (!measureOnly && pool.Tiles.Count + letters.Length + SpareTiles(project, id) > HardwareProfile.BackgroundTiles)
                throw new ProjectException(ScreenStage.IsStage(id) ? new(Severity.Error, "GGS222",
                    $"{ScreenStage.NameOf(project, id)}: its picture and words need {pool.Tiles.Count + letters.Length + LargeTiles(project, id)} different tiles on the {HardwareProfile.For(target).DisplayName}; at most {HardwareProfile.BackgroundTiles} fit.",
                    ProjectStore.ProjectFile, Fix: "Use a plain colour or a simpler room behind it, turn on the box behind the words, or take out some ornaments.") : new(Severity.Error, "GGS220",
                    $"Tileset \"{id}\" uses {pool.Tiles.Count} different tiles{(letters.Length > 0 ? $" and the game's words need {letters.Length} letters" : "")}{(SpareTiles(project, id) is > 0 and var spare ? $", with {spare} more for large letters and portraits" : "")}; at most {HardwareProfile.BackgroundTiles} fit beside the sprites.",
                    $"tiles/{id}.json", Fix: "Reuse tiles, or move some rooms to another tileset."));
            var bytes = pool.ToBytes();
            sizes[id] = bytes.Length;
            blocks.Add(new($"tiles_{C(id)}", $"Tileset \"{id}\"", bytes, [($"tiles_{C(id)}", "unsigned char", 0)]));
        }

        // The letters come last, then large ones and portraits, and below those whatever rests.
        int firstFree = HardwareProfile.BackgroundTiles - letters.Length - tilesetIds.Max(t => SpareTiles(project, t));
        var rests = RestPlan.For(project, target, firstFree - sizes.Values.Max() / HardwareProfile.BytesPerTile, firstFree);

        foreach (string id in roomIds)
        {
            var room = project.Rooms[id];
            var cells = mapped[room.Tileset];
            var bytes = new List<byte>();
            var set = project.Tilesets[room.Tileset];
            byte Hold(int x, int y) => room.IsSolid(x, y, set) ? (byte)1 : room.IsLedge(x, y, set) ? (byte)2 : (byte)0;
            // A long level is read a column at a time, so its columns come one after another, with what is solid in bits that the console ignores.
            var order = room.IsLong ? Enumerable.Range(0, room.Tiles.Length).Select(i => i % room.Height * room.Width + i / room.Height) : Enumerable.Range(0, room.Tiles.Length);
            foreach (int i in order)
            {
                var cell = room.Tiles[i];
                var tile = cells[cell.Index]; // may itself be a mirror image of an earlier tile
                ushort entry = TileConverter.MapEntry(new(tile.Index, tile.FlipX ^ cell.FlipX, tile.FlipY ^ cell.FlipY));
                if (!room.Front.IsDefaultOrEmpty && room.Front[i]) entry |= 0x1000; // in front of sprites
                if (room.IsLong) entry |= (ushort)(Hold(i % room.Width, i / room.Width) << 13);
                bytes.Add((byte)entry);
                bytes.Add((byte)(entry >> 8));
            }
            int solidAt = bytes.Count;
            if (!room.IsLong)
                for (int y = 0; y < room.Height; y++)
                    for (int x = 0; x < room.Width; x++) bytes.Add(Hold(x, y));
            blocks.Add(new($"room_{C(id)}", $"Room \"{id}\"", [.. bytes],
                [($"map_{C(id)}", "unsigned int", 0), .. room.IsLong ? [] : new[] { ($"solid_{C(id)}", "unsigned char", solidAt) }]));
        }

        // Only kinds that a room uses are worth their space.
        var (sprites, objects) = ConvertSprites(measureOnly, project, roomIds);
        foreach (var (i, set) in sprites.Pictures.Chunk(SpritePlan.PicturesInSet).Index())
            blocks.Add(new($"pictures_{i}", $"Sprites {i * SpritePlan.PicturesInSet} to {i * SpritePlan.PicturesInSet + set.Length - 1}", [.. set.SelectMany(b => b)], [($"pictures_{i}", "unsigned char", 0)]));
        if (Portraits(project).Any()) blocks.Add(new("portraits", "Portraits", [.. Portraits(project).SelectMany(id => project.Sprites[project.Speakers[id].Sprite!] is var s ? FrameTiles(s, ScreenPicture.Still(s)) : [])], [("ggs_portraits", "unsigned char", 0)]));
        var songs = Used(project, "SONG_", project.Songs.Keys, "play-music", "song", project.Rooms.Values.Select(r => r.Music).Concat(Screen.All(project).Select(x => x.Screen.Music)));
        var sounds = Used(project, "SOUND_", project.Sounds.Keys, "play-sound", "sound", KindsIn(project).Where(project.Objects.ContainsKey).Select(k => project.Objects[k]).SelectMany(k => new[] { k.Touch == TouchAction.None ? null : k.Sound, k.Strength > 0 ? k.BeatenSound : null, k.Shot is null ? null : k.ShotSound }).Append(project.Attack?.Sound).Append(project.Rooms.Values.Any(r => r.Side) ? project.Jump.Sound : null).Concat(project.Speakers.Values.Select(s => s.Voice)));
        foreach (string id in songs) blocks.Add(new($"song_{C(id)}", $"Music \"{id}\"", Tune.Of(project.Songs[id]).Bytes, [($"song_{C(id)}", "unsigned char", 0)]));
        foreach (string id in sounds) blocks.Add(new($"sound_{C(id)}", $"Sound \"{id}\"", Tune.Of(project.Sounds[id]).Bytes, [($"sound_{C(id)}", "unsigned char", 0)]));
        var said = SaidIn(project).ToList();
        foreach (var (i, text) in said.Index()) blocks.Add(new($"said_{i}", CodeGenerator.OneLine(text), [.. System.Text.Encoding.UTF8.GetBytes(text), 0], [($"said_{i}", "char", 0)]));
        return new(target, project, BankAllocator.Plan(blocks), roomIds, tilesetIds, sizes, sprites, objects) { Rests = rests, Moving = moving, Said = said, Mapped = mapped, Letters = letters, SongIds = songs, Sounds = [.. sounds.Select(s => new SoundData(s, Tune.Of(project.Sounds[s]).Channels))] };
    }

    /// <summary>The kinds of object that a room holds, or that a script names, such as KIND_CRATE.</summary>
    public static IEnumerable<string> KindsIn(Project project)
    {
        var kinds = NamedKinds(project).ToHashSet();
        // What something leaves behind may leave something behind in turn.
        for (var more = new Queue<string>(kinds); more.TryDequeue(out var id);)
            if (project.Objects.GetValueOrDefault(id)?.Leaves is { } leaves && project.Objects.ContainsKey(leaves) && kinds.Add(leaves)) more.Enqueue(leaves);
        return kinds.Order(StringComparer.Ordinal);
    }
    private static IEnumerable<string> NamedKinds(Project project) => project.Rooms.Values.SelectMany(r => r.Objects).Select(o => o.Kind)
        .Concat(project.Events.Values.SelectMany(e => e.Rules).SelectMany(r => r.If.Add(r.When)).Select(p => p["kind"]).Where(k => k.Length > 0))
        .Concat(ScriptKinds(project));
    private static IEnumerable<string> ScriptKinds(Project project) => project.Objects.Keys.Where(id => project.Scripts.Values.Any(text => System.Text.RegularExpressions.Regex.IsMatch(text, $@"\b{KindName(id)}\b")));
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
        if (project.Scripts.Values.Any(ScriptSpeaks)) return new([.. Enumerable.Range(' ', 95).Select(c => (char)c)]);
        var spoken = project.Events.Values.SelectMany(e => e.Rules).SelectMany(r => r.Then).Where(p => p.Is is "say" or "ask").ToList();
        // The marker shows that there is more to read, and which answer is chosen.
        var said = spoken.SelectMany(p => p["text"]).Concat(spoken.Where(p => p.Is == "ask").SelectMany(p => EventCatalogue.Answers(p)).SelectMany(a => a)).Concat(spoken.Count > 0 ? ">" : "")
            .Concat(spoken.Select(p => project.Speakers.GetValueOrDefault(p["who"])?.Name ?? "").SelectMany(n => n)).Concat(Screen.All(project).SelectMany(s => s.Screen.Letters)).Where(c => c is > ' ' and <= '~').Distinct().Order().ToArray();
        return said.Length == 0 ? "" : " " + new string(said);
    }

    internal static bool ScriptSpeaks(string script) => script.Contains("ggs_say", StringComparison.Ordinal) || script.Contains("ggs_speak", StringComparison.Ordinal) || script.Contains("ggs_ask", StringComparison.Ordinal);

    /// <summary>One picture of a sprite. Tall sprites use pairs of tiles, one above the other, so it goes column by column.</summary>
    private static List<byte> FrameTiles(Sprite sprite, Cell cell)
    {
        var bytes = new List<byte>();
        var pixels = TileConverter.Flip(sprite.Frames[cell.Index], sprite.FrameWidth, cell.FlipX, cell.FlipY);
        for (int column = 0; column < sprite.FrameWidth; column += 8)
            for (int row = 0; row < sprite.FrameHeight; row += 8)
            {
                var tile = new byte[64];
                for (int p = 0; p < 64; p++) tile[p] = pixels[(row + p / 8) * sprite.FrameWidth + column + p % 8];
                bytes.AddRange(TileConverter.ToPlanar(tile));
            }
        return bytes;
    }

    /// <summary>
    /// The entry of the sprites' palette that is nearest to the words box, and goes behind a portrait.
    /// Entry 0 is the colour outside the picture, so it cannot be used.
    /// </summary>
    internal static int BehindPortrait(Project project, string tileset, Target target)
    {
        var box = project.Palettes[project.Tilesets[tileset].Palette].For(target)[Ink(project, tileset).Dark];
        var sprites = project.Palettes[project.Sprites[project.Settings.Player.Sprite].Palette].For(target);
        return Enumerable.Range(1, 15).MinBy(i => { int r = sprites[i].R - box.R, g = sprites[i].G - box.G, b = sprites[i].B - box.B; return r * r * 3 + g * g * 6 + b * b; });
    }

    /// <summary>The kinds that can be seen in a room: those placed in it, what they leave behind, and any that a script names.</summary>
    private static IEnumerable<string> KindsSeenIn(Project project, Room room)
    {
        var kinds = new HashSet<string>();
        foreach (string id in room.Objects.Select(o => o.Kind).Concat(ScriptKinds(project)))
            for (string? next = id; next is not null && project.Objects.TryGetValue(next, out var kind) && kinds.Add(next); next = kind.Leaves) { }
        return kinds;
    }

    /// <summary>
    /// Every picture the game uses, and which of them each room needs. The player has two frames for each of
    /// down, up, left and right. The hardware cannot mirror sprites, so mirrored frames are stored.
    /// </summary>
    private static (SpritePlan Plan, ImmutableArray<ObjectFrames> Objects) ConvertSprites(bool measureOnly, Project project, IReadOnlyList<string> roomIds)
    {
        var known = new Dictionary<(string Sprite, Cell Cell), int>();
        var pictures = ImmutableArray.CreateBuilder<byte[]>();
        int Frame(string id, Cell cell)
        {
            if (known.TryGetValue((id, cell), out int index)) return index;
            known[(id, cell)] = index = known.Count;
            pictures.Add([.. FrameTiles(project.Sprites[id], cell)]);
            return index;
        }

        string who = project.Settings.Player.Sprite;
        var player = Validator.PlayerAnimations.SelectMany(name => Enumerable.Range(0, 2).Select(i => project.Sprites[who].Animations[name] is var steps ? steps[i % steps.Length] : default))
            .Select(c => Frame(who, c)).ToImmutableArray();
        ImmutableArray<int> weapon = project.Attack is { } attack ? [.. Enumerable.Range(0, 4).Select(way => Frame(attack.Sprite, Looks(attack.Sprite, way)))] : [];
        int always = known.Count;
        var objects = KindsIn(project).Select(id =>
        {
            string look = project.Objects[id].Sprite;
            var animations = project.Sprites[look].Animations;
            int shot = project.Objects[id].Shot is { } s ? Frame(s, Looks(s, 0)) : -1;
            if (project.Objects[id].Acts && ObjectKind.Faces(project.Sprites[look]))
                return new ObjectFrames(id, [.. Validator.PlayerAnimations.SelectMany(name => Enumerable.Range(0, 2).Select(i => Frame(look, animations[name][i % animations[name].Length])))], true, shot);
            return new ObjectFrames(id, [.. (animations.GetValueOrDefault("idle") is { IsDefaultOrEmpty: false } idle ? idle : animations.Values.First()).Select(c => Frame(look, c))], Shot: shot);
        }).ToImmutableArray();
        // What flies or is swung has one picture, or one for each way.
        Cell Looks(string id, int way) => project.Sprites[id] is var s && ObjectKind.Faces(s) ? s.Animations[Validator.PlayerAnimations[way]][0]
            : s.Animations.GetValueOrDefault("idle") is { IsDefaultOrEmpty: false } idle ? idle[0] : s.Animations.Values.First()[0];

        var byKind = objects.ToDictionary(o => o.Kind);
        var plan = SpritePlan.For([.. pictures], player, weapon, always, roomIds.Select(id => (id, KindsSeenIn(project, project.Rooms[id]).Where(byKind.ContainsKey).SelectMany(k => byKind[k].Frames.Add(byKind[k].Shot)).Where(p => p >= always))));
        if (!measureOnly && plan.Slots * SpritePlan.TilesEach + HudTiles(project) > HardwareProfile.SpriteTiles)
            throw new ProjectException(new(Severity.Error, "GGS221", $"{RoomName(project, plan.Fullest)}: the sprites there need {plan.Slots * SpritePlan.TilesEach + HudTiles(project)} tiles; at most {HardwareProfile.SpriteTiles} fit at once.",
                ScreenStage.IsStage(plan.Fullest) ? ProjectStore.ProjectFile : $"rooms/{plan.Fullest}.json", Fix: "Move some kinds of object to another room, take out some animation frames, or use one sprite for several objects."));
        if (!measureOnly && (pictures.Count > SpritePlan.MostPictures || objects.Sum(o => o.Frames.Length) > 255))
            throw new ProjectException(new(Severity.Error, "GGS223", $"The whole game uses {Math.Max(pictures.Count, objects.Sum(o => o.Frames.Length))} pictures of sprites; at most {SpritePlan.MostPictures} fit.", Fix: "Take out some animation frames, or use one sprite for several objects."));
        return (plan, objects);
    }
    internal static string RoomName(Project project, string id) => ScreenStage.IsStage(id) ? ScreenStage.NameOf(project, id) : $"\"{project.Rooms[id].Name}\"";

    /// <summary>Identifiers only hold a-z, 0-9 and hyphens, so this cannot make two names collide.</summary>
    public static string C(string id) => id.Replace('-', '_').Replace('~', '0');
}

/// <summary>Writes the game data as C that a person can read.</summary>
public static class CodeGenerator
{
    internal const string Banner = "/* Generated by GGS. Changes here are lost on the next build. */\n";

    public static SortedDictionary<string, string> Generate(GameData data, CodePlan? plan = null)
    {
        plan ??= CodePlan.For(data.Project);
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["ggs_data.h"] = Header(data, plan), ["ggs_data.c"] = Tables(data) };
        foreach (var (name, text) in EventCode.Generate(data, plan)) files[name] = text;
        // The marker makes compiler messages name the user's own file and line.
        foreach (var (id, script) in data.Project.Scripts) files[$"script_{id}.c"] = $"#line 1 \"scripts/{id}.c\"\n{script}\n";
        foreach (var (number, blocks) in data.Banks.Banks) files[$"ggs_bank{number}.c"] = Bank(number, blocks);
        return files;
    }

    private static string Header(GameData d, CodePlan plan)
    {
        var s = new StringBuilder(Banner);
        s.Append("#ifndef GGS_DATA_H\n#define GGS_DATA_H\n#include \"ggs_engine.h\"\n\n");
        for (int i = 0; i < d.RoomIds.Count; i++) s.Append($"#define ROOM_{GameData.C(d.RoomIds[i]).ToUpperInvariant()} {i}\n");
        var start = d.Project.Settings.Player;
        s.Append($"\n#define ggs_start_room ROOM_{GameData.C(start.Room).ToUpperInvariant()}\n#define ggs_start_x {start.X}\n#define ggs_start_y {start.Y}\n");
        // Pixels to walk in this frame.
        string step = start.Speed switch { WalkSpeed.Slow => "((ggs_state.ticks & 3) != 0)", WalkSpeed.Quick => "((ggs_state.ticks & 1) + 1)", WalkSpeed.Fast => "2", _ => "1" };
        s.Append($"#define ggs_player_step {step}\n#define ggs_player_steady {(start.Speed == WalkSpeed.Normal ? 1 : 0)}\n");
        s.Append($"/* Pictures of sprites, each of four tiles: in the whole game, and the most in one room. */\n#define ggs_picture_count {d.Sprites.Pictures.Length}\n#define ggs_pictures_always {d.Sprites.Always}\n#define ggs_picture_slots {d.Sprites.Slots}\n/* Things that can rest as part of the background, in one room. */\n#define ggs_rest_count {d.Rests.Most}\n\n");
        for (int i = 0; i < d.Project.Variables.Length; i++) s.Append($"#define VAR_{GameData.C(d.Project.Variables[i].Name).ToUpperInvariant()} ggs_vars[{i}]\n");
        s.Append($"#define ggs_var_count {Math.Max(1, d.Project.Variables.Length)}\nextern const unsigned char ggs_var_starts[];\n\n");
        var p = d.Project;
        var kinds = d.Objects.Select(o => p.Objects[o.Kind]).ToList();
        s.Append($"/* What this game uses, so that the engine leaves out the rest. */\n#define ggs_has_movers {(kinds.Any(k => k.Acts) ? 1 : 0)}\n#define ggs_has_touch {(kinds.Any(k => k.Touch != TouchAction.None) ? 1 : 0)}\n");
        bool Uses(string call, params string[] parts) => p.Scripts.Values.Any(x => x.Contains(call, StringComparison.Ordinal)) || p.Events.Values.SelectMany(e => e.Rules).SelectMany(r => r.If.Add(r.When)).Any(x => parts.Contains(x.Is));
        bool Does(string call, params string[] parts) => p.Scripts.Values.Any(x => x.Contains(call, StringComparison.Ordinal)) || p.Events.Values.SelectMany(e => e.Rules).SelectMany(r => r.Then).Any(x => parts.Contains(x.Is));
        s.Append($"#define ggs_kind_count {Math.Max(1, kinds.Count())}\n");
        s.Append($"#define ggs_moving_tiles {(d.Moving.Count == 0 ? 0 : d.Moving.Values.Max(m => m.Count))}   /* the most in one set */\n#define ggs_walks_player {(Does("ggs_walk_player", "walk-player") ? 1 : 0)}\n#define ggs_walks_objects {(Does("ggs_walk_object", "walk-object") ? 1 : 0)}\n#define ggs_looks {(Does("ggs_look_at", "look-at") ? 1 : 0)}\n");
        bool shooters = kinds.Any(k => k.Shot is not null), throws = p.Attack?.Way == AttackWay.Throw;
        bool fights = p.Attack is not null || Uses("ggs_hit_object", "object-beaten", "any-beaten") || Uses("ggs_beaten") || p.Rooms.Values.Any(r => r.Side) && kinds.Any(k => k.CanBeJumpedOn);
        s.Append($"#define ggs_has_fights {(fights ? 1 : 0)}\n#define ggs_has_shooters {(shooters ? 1 : 0)}\n#define ggs_has_shots {(shooters || throws ? 1 : 0)}\n#define ggs_finds_ways {(kinds.Any(k => k.Follows) ? 1 : 0)}\n#define ggs_counts_kinds {(Uses("ggs_count_kind", "none-left") ? 1 : 0)}\n#define ggs_has_attack {(p.Attack is null ? 0 : 1)}\n");
        if (p.Attack is { } attack)
        {
            s.Append($"#define ggs_attack_throws {(throws ? 1 : 0)}\n#define ggs_attack_button GGS_BUTTON_{attack.Button}\n#define ggs_attack_strength {attack.Strength}\nextern const unsigned char ggs_weapon_frames[4];\n");
            if (attack.Sound is { } swish) s.Append($"#define ggs_attack_sound SOUND_{GameData.C(swish).ToUpperInvariant()}\n");
            if (attack.Needs is { } needs) s.Append($"#define ggs_attack_needs VAR_{GameData.C(needs).ToUpperInvariant()}\n#define ggs_attack_uses_up {(attack.UsesUp ? 1 : 0)}\n");
        }
        s.Append($"#define ggs_has_side {(p.Rooms.Values.Any(r => r.Side) ? 1 : 0)}\n#define ggs_jump_button GGS_BUTTON_{p.Jump.Button}\n#define ggs_jump_speed {PlayerJump.Speed(p.Jump.Height)}\n");
        var longs = p.Rooms.Values.Where(r => r.IsLong).ToList();
        s.Append($"#define ggs_has_long {(longs.Count > 0 ? 1 : 0)}\n#define ggs_has_checkpoints {(kinds.Any(k => k.Touch == TouchAction.Checkpoint) ? 1 : 0)}\n");
        if (longs.Count > 0) s.Append($"#define ggs_long_objects {Math.Max(1, longs.Max(r => r.Objects.Length))}   /* the most in one long level */\n");
        if (p.Jump.Sound is { } hop && p.Rooms.Values.Any(r => r.Side)) s.Append($"#define ggs_jump_sound SOUND_{GameData.C(hop).ToUpperInvariant()}\n");
        s.Append($"#define ggs_has_health {(p.Health is null ? 0 : 1)}\n");
        if (p.Health is { } health) s.Append($"#define ggs_health VAR_{GameData.C(health).ToUpperInvariant()}\n#define ggs_health_var {p.Variables.ToList().FindIndex(v => v.Name == health)}\n#define ggs_health_full {p.Variables.First(v => v.Name == health).Start}\n");
        s.Append($"#define ggs_scripts_load_tiles {(p.Scripts.Values.Any(x => x.Contains("SMS_load", StringComparison.Ordinal) || x.Contains("SMS_VRAM", StringComparison.Ordinal)) ? 1 : 0)}   /* then every room loads its own again */\n");
        s.Append($"#define ggs_hud_count {p.Hud.Length}\nextern const unsigned char ggs_hud_total;\nextern const ggs_hud_item ggs_hud[];\nextern const unsigned char ggs_hud_tiles[];\n");
        s.Append($"#define ggs_screen_count {p.Screens.Count + p.Cards.Count}\nextern const ggs_screen ggs_screens[];\n");
        foreach (var (kind, macro) in new[] { (ScreenKind.Title, "GGS_TITLE"), (ScreenKind.GameOver, "GGS_GAME_OVER"), (ScreenKind.Ending, "GGS_ENDING") })
            s.Append($"#define {macro} {(p.Screens.ContainsKey(kind) ? p.Screens.Keys.ToList().IndexOf(kind).ToString() : "GGS_NO_SCREEN")}\n");
        s.Append($"#define ggs_first_card {p.Screens.Count}\n#define ggs_card_count {p.Cards.Count}\n#define ggs_card_cells {p.Rooms.Where(r => !ScreenStage.IsStage(r.Key)).Max(r => r.Value.IsLong ? (r.Value.Objects.Length * 9 + 130) / 2 : r.Value.Width * r.Value.Height)}   /* the largest room, which a chapter screen puts back */\n#define ggs_has_entries {(p.Cards.Values.Any(c => !c.Entries.IsEmpty) ? 1 : 0)}\n");
        foreach (var (i, id) in p.Cards.Keys.Index()) s.Append($"#define CARD_{GameData.C(id).ToUpperInvariant()} {i}\n");
        bool asks = p.Events.Values.SelectMany(e => e.Rules).SelectMany(r => r.Then).Any(x => x.Is == "ask") || p.Scripts.Values.Any(x => x.Contains("ggs_ask", StringComparison.Ordinal));
        s.Append($"#define ggs_fades {(p.Fades ? 1 : 0)}\n#define ggs_letter_frames {(int)p.WordPace}\n#define ggs_asks {(asks ? 1 : 0)}\n#define ggs_speaker_count {p.Speakers.Count}\n#define ggs_has_portraits {(GameData.Portraits(p).Any() ? 1 : 0)}\n");
        if (GameData.Portraits(p).Any()) s.Append($"#define ggs_portrait_bank {d.Banks.BankOf["portraits"]}\nextern const unsigned char ggs_portraits[];\n");
        if (p.Speakers.Count > 0) s.Append("extern const ggs_speaker ggs_speakers[];\n");
        foreach (var (i, id) in p.Speakers.Keys.Index()) s.Append($"#define SPEAKER_{GameData.C(id).ToUpperInvariant()} {i}\n");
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
        string shape = string.Join(',', d.RoomIds.Where(id => !ScreenStage.IsStage(id))) + '|' + string.Join(',', d.Project.Variables.Select(v => v.Name))
            + (GameData.Remembered(d.Project) is > 0 and var remembered ? $"|{remembered}" : "");
        s.Append("/* Banks that code is kept in. The linker knows their numbers. */\n#define GGS_BANK(symbol) ((unsigned char)(unsigned int)(symbol))\n");
        foreach (string name in new[] { CodePlan.Screens }.Concat(plan.ScriptsInBank ? [CodePlan.Scripts] : []).Concat(plan.Sheets.Select((_, i) => CodePlan.EventsName(i)))) s.Append($"extern const unsigned char {CodePlan.BankSymbol(name)}[];\n");
        s.Append($"#define ggs_saves {(d.Project.Saves ? 1 : 0)}\n#define ggs_save_mark 0x{shape.Aggregate(0x1505u, (h, c) => h * 33 + c) & 0xFFFF | 1:X4}\n");
        // In steps, because the engine is compiled again whenever this file changes, which should not happen for every word.
        s.Append($"\n#define ggs_longest_answers {Dialogue.MostAnswers * (Dialogue.LongestAnswer + 1)}\n");
        if (d.Said.Count > 0) s.Append($"\n#define ggs_longest_said {(d.Said.Max(t => Encoding.UTF8.GetByteCount(t)) / 100 + 1) * 100 + 1}\n");
        s.Append($"\n#define ggs_letter_count {d.Letters.Length}\nextern const unsigned char ggs_letters[];\n");
        s.Append("extern const ggs_room ggs_rooms[];\nextern const ggs_tileset ggs_tilesets[];\n");
        s.Append("extern const ggs_picture_set ggs_picture_sets[];\nextern const ggs_object_kind ggs_object_kinds[];\nextern const unsigned char ggs_object_frames[];\nextern const unsigned char ggs_player_frames[8];\nextern const unsigned char ggs_player_palette[];\nextern const unsigned int ggs_rest_tile;     /* the first tile for things that rest. Other words can move it. */\n\n#endif\n");
        return s.ToString();
    }

    /// <summary>Names for scripts, such as OBJECT_PORCH_CRATE_1. Names that would clash after tidying are left out.</summary>
    private static IEnumerable<(string Name, int Value)> ObjectNames(GameData d) =>
        Unique(d.RoomIds.Where(id => !ScreenStage.IsStage(id)).SelectMany(id => d.Project.Rooms[id].Objects.Select((o, i) => ($"OBJECT_{id}_{o.Name}", i))));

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
        if (d.Rests.Most > 0) s.Append($"const unsigned int ggs_rest_tile = {d.Rests.FirstTile};\n");
        s.Append($"const unsigned char ggs_var_starts[] = {{ {(d.Project.Variables.IsEmpty ? "0" : string.Join(", ", d.Project.Variables.Select(v => v.Start)))} }};\n");
        s.Append($"/* The letters used by the game's words, so that no others take up space. */\nconst unsigned char ggs_letters[] = {{ {(d.Letters.Length == 0 ? "0" : string.Join(", ", d.Letters.Select(c => (int)c)))} }};\n\n");

        void PaletteTable(string name, IEnumerable<Rgb> colours) =>
            s.Append($"const unsigned char {name}[] = {{ {string.Join(", ", colours.SelectMany(c => hw.Encode(c)).Select(b => $"0x{b:X2}"))} }};\n");

        foreach (string id in d.TilesetIds)
        {
            PaletteTable($"palette_{GameData.C(id)}", d.Project.Palettes[d.Project.Tilesets[id].Palette].For(d.Target));
            s.Append($"extern const unsigned char tiles_{GameData.C(id)}[];\n");
            if (d.Rests.Most > 0) s.Append($"static const unsigned char near_{GameData.C(id)}[16] = {{ {string.Join(", ", d.Rests.Near[id].Select(n => n ?? 255))} }};\n");
        }
        // Sprites never show their entry 0, but the area outside the picture does, so match the first room.
        var backdrop = d.Project.Palettes[d.Project.Tilesets[d.Project.Rooms[settings.Player.Room].Tileset].Palette].For(d.Target)[0];
        var sprite = d.Project.Palettes[d.Project.Sprites[settings.Player.Sprite].Palette].For(d.Target);
        PaletteTable("ggs_player_palette", sprite.SetItem(0, backdrop));
        s.Append($"\n/* Two frames each: down, up, left, right. */\nconst unsigned char ggs_player_frames[8] = {{ {string.Join(", ", d.Sprites.Player)} }};\n");

        if (!d.Sprites.Weapon.IsEmpty) s.Append($"/* What the player swings or throws: down, up, left, right. */\nconst unsigned char ggs_weapon_frames[4] = {{ {string.Join(", ", d.Sprites.Weapon)} }};\n");
        // C does not allow empty tables, so a game without objects gets one unused entry.
        s.Append("\nconst ggs_object_kind ggs_object_kinds[] = {\n");
        int first = 0;
        foreach (var o in d.Objects)
        {
            var kind = d.Project.Objects[o.Kind];
            s.Append($"  {{ {(kind.Pushable ? "GGS_SOLID | GGS_PUSHABLE" : kind.Solid ? "GGS_SOLID" : "0")}{(o.Faces ? " | GGS_FACES" : "")}{(kind.StaysBeaten ? " | GGS_STAYS_BEATEN" : "")}{(RestPlan.CanRest(d.Project, kind) ? " | GGS_CAN_REST" : "")}, {first}, {o.Frames.Length}, GGS_MOVES_{(kind.Moves == Movement.None && kind.Shot is not null ? "STAND" : kind.Moves.ToString().ToUpperInvariant())}, {kind.Pace switch { Pace.Slow => 3, Pace.Normal => 1, _ => 0 }}, {kind.Sight}, GGS_TOUCH_{kind.Touch.ToString().ToUpperInvariant()}, {Counter(kind)}, {kind.Amount}, {Sound(kind)}, {(kind.IsRemembered ? 1 : 0)}, {kind.Strength}, {(kind.Leaves is { } left ? GameData.KindName(left) : "GGS_NO_KIND")}, {Heard(kind.Strength > 0 ? kind.BeatenSound : null)}, {(o.Shot < 0 ? "GGS_NO_SHOT" : o.Shot)}, {Heard(kind.Shot is null ? null : kind.ShotSound)} }}, /* {o.Kind} */\n");
            first += o.Frames.Length;
        }
        if (d.Objects.IsEmpty) s.Append("  { 0 }\n");
        s.Append($"}};\nconst unsigned char ggs_object_frames[] = {{ {(first == 0 ? "0" : string.Join(", ", d.Objects.SelectMany(o => o.Frames)))} }};\n");

        foreach (var (id, moves) in d.Moving)
        {
            s.Append($"\n/* Tiles of \"{id}\" whose pictures change: place, how many, how fast, and where they are. */\nextern const unsigned char moving_{GameData.C(id)}[];\nstatic const ggs_moving moves_{GameData.C(id)}[] = {{\n");
            foreach (var m in moves) s.Append($"  {{ {m.Slot}, {m.Frames}, {(int)m.Pace}, moving_{GameData.C(id)} + {m.Offset} }},\n");
            s.Append("};\n");
        }
        var sets = Enumerable.Range(0, (d.Sprites.Pictures.Length + SpritePlan.PicturesInSet - 1) / SpritePlan.PicturesInSet).ToList();
        s.Append($"\n/* The pictures of sprites, {SpritePlan.PicturesInSet} at a time. */\n").AppendJoin("", sets.Select(i => $"extern const unsigned char pictures_{i}[];\n"))
            .Append($"const ggs_picture_set ggs_picture_sets[] = {{ {string.Join(", ", sets.Select(i => $"{{ {d.Banks.BankOf[$"pictures_{i}"]}, pictures_{i} }}"))} }};\n");
        s.Append("\nconst ggs_tileset ggs_tilesets[] = {\n");
        foreach (string id in d.TilesetIds)
        {
            var ink = GameData.Ink(d.Project, id);
            s.Append($"  {{ {d.Banks.BankOf[$"tiles_{GameData.C(id)}"]}, tiles_{GameData.C(id)}, {d.TilesetBytes[id]}, palette_{GameData.C(id)}, {ink.Dark}, {ink.Light}, {GameData.BehindPortrait(d.Project, id, d.Target)}, {(d.Rests.Most > 0 ? $"near_{GameData.C(id)}" : "0")}, {(d.Moving.TryGetValue(id, out var moves) ? $"{moves.Count}, {d.Banks.BankOf[$"moving_{GameData.C(id)}"]}, moves_{GameData.C(id)}" : "0, 0, 0")} }}, /* {id} */\n");
        }
        s.Append("};\n");

        var kinds = d.Objects.Select(o => o.Kind).ToList();
        foreach (string id in d.RoomIds)
        {
            string c = GameData.C(id);
            var room = d.Project.Rooms[id];
            s.Append($"\n/* Room \"{id}\" */\nextern const unsigned int map_{c}[];\n{(room.IsLong ? "" : $"extern const unsigned char solid_{c}[];\n")}");
            if (d.Sprites.InRoom[id] is { IsEmpty: false } seen) s.Append($"static const unsigned char pictures_in_{c}[] = {{ {string.Join(", ", seen.Select(p => p < 0 ? 255 : p))} }};\n");
            if (!room.Objects.IsEmpty)
            {
                bool Walks(PlacedObject o) => d.Project.Objects[o.Kind].Moves is Movement.Path or Movement.Guard && !o.Path.IsEmpty;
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
        var firsts = new Dictionary<string, int>();
        foreach (string id in d.RoomIds)
        {
            string c = GameData.C(id);
            var room = d.Project.Rooms[id];
            s.Append($"  {{ {room.Width}, {room.Height}, {((List<string>)d.TilesetIds).IndexOf(room.Tileset)}, {d.Banks.BankOf[$"room_{c}"]}, map_{c}, {(room.IsLong ? "0" : $"solid_{c}")}, {room.Exits.Length}, {(room.Exits.IsEmpty ? "0" : $"exits_{c}")}, {room.Objects.Length}, {(room.Objects.IsEmpty ? "0" : $"objects_{c}")}, {(room.Music is null ? "GGS_KEEP_MUSIC" : room.Music == Room.Silence ? "GGS_SILENCE" : $"SONG_{GameData.C(room.Music).ToUpperInvariant()}")}, {(firsts[id] = GameData.StageOfLong(d.Project, id) ? GameData.RememberedRooms(d.Project) : ScreenStage.IsStage(id) ? firsts.GetValueOrDefault(ScreenStage.Behind(d.Project, id) ?? "") : before)}, {(Budget.SpritesOnALine(d.Project, room, d.Target, tens: true, flying: true, rests: d.Rests) > HardwareProfile.SpritesPerLine ? 1 : 0)}, {(room.Side ? 1 : 0)}, {d.Sprites.InRoom[id].Length}, {(d.Sprites.InRoom[id].IsEmpty ? "0" : $"pictures_in_{c}")} }}, /* {id} */\n");
            if (!ScreenStage.IsStage(id)) before += room.Objects.Length;
        }
        return s.Append("};\n").ToString();

        string Counter(ObjectKind k) => k.Touch == TouchAction.Hurt ? "ggs_health_var" : k.Touch is TouchAction.None or TouchAction.Checkpoint ? "0" : d.Project.Variables.ToList().FindIndex(v => v.Name == k.Counter).ToString();
        string Heard(string? id) => id is null ? "GGS_NO_SOUND" : $"SOUND_{GameData.C(id).ToUpperInvariant()}";
        string Sound(ObjectKind k) => Heard(k.Touch != TouchAction.None ? k.Sound : null);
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
        s.Append("};\n\n");
        if (p.Speakers.Count > 0)
        {
            var portraits = GameData.Portraits(p).ToList();
            s.Append("const ggs_speaker ggs_speakers[] = {\n");
            foreach (var (id, x) in p.Speakers) s.Append($"  {{ {Text(x.Name)}, {(x.Sprite is null ? "GGS_NO_PORTRAIT" : portraits.IndexOf(id))}, {(x.Voice is null ? "GGS_NO_SOUND" : $"SOUND_{GameData.C(x.Voice).ToUpperInvariant()}")} }}, /* {id} */\n");
            s.Append("};\n\n");
        }
        var screens = Screen.All(p).ToList();
        foreach (var (i, x) in screens.Select(x => x.Screen).Index())
        {
            if (!x.WordsText.IsEmpty) s.Append($"static const char *const words_{i}[] = {{ {string.Join(", ", x.WordsText.Select(Text))} }};\n");
            if (x.Entries.IsEmpty) continue;
            string Var(string? name) => name is null ? "GGS_NO_VAR" : p.Variables.ToList().FindIndex(v => v.Name == name).ToString();
            s.Append($"static const ggs_entry entries_{i}[] = {{\n");
            foreach (var e in x.Entries)
                s.Append($"  {{ {Text(x.EntryText(e, false))}, {(e.Needs is null ? "0" : Text(x.EntryText(e, true)))}, {Var(e.Done)}, {Var(e.Needs)}, GGS_ENTRY_{e.Goes.ToString().ToUpperInvariant()}, {(e.Goes == EntryGoes.Room ? $"ROOM_{GameData.C(e.Room!).ToUpperInvariant()}, {e.X}, {e.Y}" : "0, 0, 0")} }},\n");
            s.Append("};\n");
        }
        s.Append("const ggs_screen ggs_screens[] = {\n");
        int n = 0;
        foreach (var (_, kind, x) in screens)
        {
            string Lines(IEnumerable<string> lines, int count) => string.Join(", ", lines.Select(Text).Concat(Enumerable.Repeat("0", count)).Take(count));
            string music = x.Music is null ? "GGS_KEEP_MUSIC" : x.Music == Room.Silence ? "GGS_SILENCE" : $"SONG_{GameData.C(x.Music).ToUpperInvariant()}";
            var at = x.Layout(kind);
            var words = x.WordsText;
            string who = kind is { } k ? k.ToString() : Printable(x.Title);
            // Decorated screens have the block behind their words in the picture already.
            int wide = x.Staging == ScreenStaging.None ? ScreenStage.PanelWidth(x, kind) : 0;
            s.Append($"  {{ ROOM_{GameData.C(x.Room ?? p.Settings.Player.Room).ToUpperInvariant()}, {(x.Room is null ? 1 : 0)}, {music}, {(x.Staging == ScreenStaging.Plain ? 0 : 1)}, {at.PanelTop}, {at.PanelEnd}, {wide}, {at.Heading}, {{ {Lines(x.HeadingText, 2)} }}, "
                + $"{at.Words}, {words.Length}, {(words.IsEmpty ? "0" : $"words_{n}")}, {at.Choices}, {{ {Lines(kind is ScreenKind.Title or ScreenKind.GameOver ? x.Choices : [], 2)} }}, {x.Entries.Length}, {x.EntryWidth}, {(x.Entries.IsEmpty ? "0" : $"entries_{n}")} }}, /* {who} */\n");
            n++;
        }
        if (n == 0) s.Append("  { 0 }\n");
        s.Append("};\n");
    }

    /// <summary>Text that cannot end a comment early.</summary>
    private static string Printable(string text) => string.Concat(text.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' ? c : '_'));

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

    /// <summary>Text for a comment: on one line, and unable to end the comment early.</summary>
    internal static string OneLine(string text) => text.Replace("*/", "* /").Replace("/*", "/ *").Replace('\n', ' ').Replace('\r', ' ').Replace('\\', '/').Replace("??", "? ?");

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
