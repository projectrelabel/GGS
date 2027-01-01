using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Ggs.Core.Sound;

namespace Ggs.Core;

public sealed record LoadResult(Project? Project, ImmutableArray<Diagnostic> Diagnostics, bool NeedsMigration);

/// <summary>Reads and writes the project folder. File names are the identifiers used everywhere else.</summary>
public static partial class ProjectStore
{
    public const string ProjectFile = "project.json";
    /// <summary>Generated code, build output and recovery copies. Never holds anything the user made.</summary>
    public const string WorkFolder = ".ggs";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        NewLine = "\n",
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    [GeneratedRegex("^[a-z][a-z0-9-]{0,39}$")]
    private static partial Regex IdPattern();
    public static bool IsValidId(string id) => IdPattern().IsMatch(id);

    [GeneratedRegex(@"^[a-z0-9-]{1,60}\.(png|jpg)$")]
    private static partial Regex ReferenceName();
    public static bool IsReferenceName(string name) => ReferenceName().IsMatch(name);

    // ---- File shapes. Property order here is the order in the file.

    private sealed record ProjectDto(int Format, string Name, string Date, Target[] Targets, PlayerDto Player, string? Author = null, string? Version = null, Dictionary<string, byte>? Variables = null, string? Health = null, HudItem[]? OnScreen = null, Dictionary<string, ScreenDto>? Screens = null, Dictionary<string, ScreenDto>? ChapterScreens = null, Dictionary<string, Speaker>? People = null, WordPace? WordPace = null, bool? Fades = null, AttackDto? Attack = null, JumpDto? Jump = null);
    private sealed record JumpDto(int Button = 1, JumpHeight Height = JumpHeight.Normal, string? Sound = null);
    private sealed record AttackDto(AttackWay Way, string Sprite, int Button = 2, int Strength = 1, string? Sound = null, string? Needs = null, bool? UsesUp = null);
    private sealed record ScreenDto(string Heading, string? Words = null, string? First = null, string? Second = null, string? Room = null, string? Music = null, string? Name = null, LookDto? Look = null, EntryDto[]? Entries = null);
    private sealed record LookDto(FrameKind? Frame = null, bool? Box = null, string? Palette = null, int? Paper = null, int? Words = null, int? Line = null, OrnamentDto[]? Ornaments = null);
    private sealed record OrnamentDto(int X, int Y, OrnamentPicture? Picture = null, string? Sprite = null, bool? Flip = null);
    private sealed record EntryDto(string Text, EntryGoes? Goes = null, string? Room = null, int? X = null, int? Y = null, string? Done = null, string? Needs = null);
    private sealed record PlayerDto(string Sprite, string Room, int X, int Y, WalkSpeed? Speed = null);
    private sealed record PaletteDto(int Format, string[] GameGear, string[] MasterSystem);
    private sealed record TilesetDto(int Format, string Image, string Palette, TileDto[] Tiles, GroupDto[]? Groups = null, string? Folder = null);
    /// <summary>Each row of tiles is one line, with spaces between the tiles. Solid is written as in a room.</summary>
    private sealed record GroupDto(string Name, string[] Tiles, string[]? Solid = null, bool? Joins = null);
    private sealed record TileDto(string? Name = null, bool? Solid = null, int? Pictures = null, Pace? Pace = null, bool? Ledge = null);
    private sealed record SpriteDto(int Format, string Image, string Palette, int FrameWidth, int FrameHeight, Dictionary<string, string[]> Animations, string? Folder = null);
    private sealed record RoomDto(int Format, string Name, string Tileset, Dictionary<string, string> Legend, string[] Tiles, string[]? Solid = null, ExitDto[]? Exits = null, PlacedDto[]? Objects = null, Trigger[]? Triggers = null, MapPosition? Map = null, ReferenceDto? Reference = null, string? Music = null, bool? Side = null);
    private sealed record ReferenceDto(string Image, double Opacity, double Scale, double X, double Y, double[]? Crop = null, bool Visible = true, bool Locked = false, bool Snap = false, bool Under = false);
    private sealed record ExitDto(int X, int Y, int Width, int Height, string To, int ToX, int ToY);

    private sealed record ObjectDto(int Format, string Name, string Sprite, bool Solid = true, bool Pushable = false, MovesDto? Moves = null, TouchDto? Touch = null, BeatenDto? Beaten = null, ShootsDto? Shoots = null);
    private sealed record BeatenDto(int Hits, string? Leaves = null, string? Sound = null, bool? Stays = null);
    private sealed record ShootsDto(string Sprite, string? Sound = null, int Sight = 6);
    private sealed record MovesDto(Movement How, Pace Pace = Pace.Normal, int Sight = 6);
    private sealed record TouchDto(TouchAction Does, string? Counter = null, int Amount = 1, string? Sound = null, bool? Returns = null);
    private sealed record PlacedDto(string Name, string Kind, int X, int Y, MapPosition[]? Path = null);

    private sealed record SongDto(int Format, string Name, int? LoopTo = null, string? Recording = null, int? Speed = null, int[]? Order = null, InstrumentDto[]? Instruments = null, string[][]? Patterns = null, string? Folder = null);
    private sealed record InstrumentDto(string Name, int[] Volume, int[]? Arpeggio = null, int Vibrato = 0, int Slide = 0);
    private sealed record SoundDto(int Format, string Name, string? Recording = null, SoundSettingsDto? Settings = null, string? Folder = null);
    private sealed record SoundSettingsDto(SoundKind Kind, int Length, int Volume, int From, int To, int Rise = 0, int Fade = 0, int Vibrato = 0, int Jump = 0, int Times = 1);

    /// <summary>Each part is one flat object: "is" says what it does, and the rest are its values.</summary>
    private sealed record EventsDto(int Format, string Name, RuleDto[] Rules, string? Room = null, string? Folder = null);
    private sealed record RuleDto(Dictionary<string, string> When, Dictionary<string, string>[] Then, Dictionary<string, string>[]? If = null);

    private static readonly (string Name, ScreenKind Kind)[] ScreenNames = [("title", ScreenKind.Title), ("game-over", ScreenKind.GameOver), ("ending", ScreenKind.Ending)];
    private static string? NullIfEmpty(string s) => s.Length == 0 ? null : s;

    private static EventPart ToPart(Dictionary<string, string> d) =>
        new(d.GetValueOrDefault("is", ""), d.Where(p => p.Key != "is").ToImmutableSortedDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal));
    private static Dictionary<string, string> ToDto(EventPart p) => new Dictionary<string, string> { ["is"] = p.Is }.Concat(p.Values).ToDictionary(v => v.Key, v => v.Value);

    private static ScreenDto ToDto(Screen s) => new(s.Heading, NullIfEmpty(s.Words), NullIfEmpty(s.First), NullIfEmpty(s.Second), s.Room, s.Music, NullIfEmpty(s.Title), ToDto(s.Look),
        s.Entries.IsEmpty ? null : [.. s.Entries.Select(e => e.Goes == EntryGoes.Room ? new EntryDto(e.Text, null, e.Room, e.X, e.Y, e.Done, e.Needs) : new(e.Text, e.Goes, Done: e.Done, Needs: e.Needs))]);
    private static LookDto? ToDto(ScreenLook l)
    {
        var dto = new LookDto(l.Frame == FrameKind.None ? null : l.Frame, l.Box ? null : false, l.Palette, l.Paper, l.Ink, l.Line,
            l.Ornaments.IsEmpty ? null : [.. l.Ornaments.Select(o => new OrnamentDto(o.X, o.Y, o.Sprite is null ? o.Picture : null, o.Sprite, o.Flip ? true : null))]);
        return dto == new LookDto() ? null : dto;
    }

    // ---- Loading

    public static LoadResult Load(string folder, Migrator? migrator = null)
    {
        var loader = new Loader(folder, migrator ?? Migrator.Default);
        var project = loader.Load();
        return new(project, [.. loader.Problems], loader.Migrated);
    }

    private sealed class Loader(string folder, Migrator migrator)
    {
        public readonly List<Diagnostic> Problems = [];
        public bool Migrated;

        private void Error(string code, string file, string message, string? fix = null, int? line = null) =>
            Problems.Add(new(Severity.Error, code, message, file, line, fix));

        public Project? Load()
        {
            if (!File.Exists(Path.Combine(folder, ProjectFile)))
            {
                Error("GGS001", ProjectFile, "There is no GGS project in this folder.");
                return null;
            }
            var dto = Read<ProjectDto>("project", ProjectFile);
            var palettes = LoadAll<PaletteDto, Palette>("palettes", "palette", ToPalette);
            var tilesets = LoadAll<TilesetDto, Tileset>("tiles", "tileset", (d, f) => ToTileset(d, f, palettes) is { } set ? set with { Folder = d.Folder ?? "" } : null);
            var sprites = LoadAll<SpriteDto, Sprite>("sprites", "sprite", (d, f) => ToSprite(d, f, palettes) is { } sprite ? sprite with { Folder = d.Folder ?? "" } : null);
            var rooms = LoadAll<RoomDto, Room>("rooms", "room", (d, f) => ToRoom(d, f, tilesets));
            var objects = LoadAll<ObjectDto, ObjectKind>("objects", "object", (d, _) => new(d.Name, d.Sprite, d.Solid || d.Pushable, d.Pushable)
            {
                Moves = d.Moves?.How ?? Movement.None, Pace = d.Moves?.Pace ?? Pace.Normal, Sight = d.Moves?.Sight ?? d.Shoots?.Sight ?? 6,
                Touch = d.Touch?.Does ?? TouchAction.None, Counter = d.Touch?.Counter ?? "", Amount = d.Touch?.Amount ?? 1, Sound = d.Touch?.Sound, Returns = d.Touch?.Returns ?? false,
                Strength = d.Beaten?.Hits ?? 0, Leaves = d.Beaten?.Leaves, BeatenSound = d.Beaten?.Sound, StaysBeaten = d.Beaten?.Stays ?? false, Shot = d.Shoots?.Sprite, ShotSound = d.Shoots?.Sound,
            });
            var events = LoadAll<EventsDto, EventSheet>("events", "events", (d, _) => new(d.Name, d.Room,
                [.. d.Rules.Select(r => new EventRule(ToPart(r.When), [.. (r.If ?? []).Select(ToPart)], [.. r.Then.Select(ToPart)]))]) { Folder = d.Folder ?? "" });
            var songs = LoadAll<SongDto, Song>("music", "song", (d, f) => ToSong(d, f) is { } song ? song with { Folder = d.Folder ?? "" } : null);
            var sounds = LoadAll<SoundDto, SoundEffect>("sounds", "sound", (d, f) => ToSound(d, f) is { } sound ? sound with { Folder = d.Folder ?? "" } : null);
            var scripts = ImmutableSortedDictionary<string, string>.Empty;
            try { scripts = ReadScripts(folder); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Error("GGS003", "scripts", e.Message); }
            var settings = dto is null ? null : ToSettings(dto);
            var references = LoadReferences();
            foreach (var (id, room) in rooms)
                if (room.Reference is { } r && !references.ContainsKey(r.Image))
                {
                    // Only a drawing aid is missing, so the project can still open and build.
                    Problems.Add(new(Severity.Warning, "GGS060", $"The reference image \"{r.Image}\" is missing.", $"rooms/{id}.json"));
                    rooms = rooms.SetItem(id, room with { Reference = null });
                }
            return settings is null || Problems.HasErrors() ? null : new(settings, palettes, tilesets, sprites, rooms) { References = references, Objects = objects, Events = events, Scripts = scripts, Songs = songs, Sounds = sounds,
                Variables = [.. (dto!.Variables ?? []).Select(v => new Variable(v.Key, v.Value))],
                Health = dto.Health, Hud = [.. dto.OnScreen ?? []], Screens = ToScreens(dto.Screens ?? []), Cards = ToCards(dto.ChapterScreens ?? []),
                Speakers = ToSpeakers(dto.People ?? []), WordPace = dto.WordPace is { } pace && Enum.IsDefined(pace) ? pace : WordPace.Quick, Fades = dto.Fades ?? true,
                Attack = dto.Attack is { } a ? new(a.Way, a.Sprite) { Button = a.Button, Strength = a.Strength, Sound = a.Sound, Needs = a.Needs, UsesUp = a.UsesUp ?? false } : null, Jump = dto.Jump is { } j ? new() { Button = j.Button, Height = j.Height, Sound = j.Sound } : new() };
        }

        private ImmutableSortedDictionary<ScreenKind, Screen> ToScreens(Dictionary<string, ScreenDto> all)
        {
            var screens = ImmutableSortedDictionary<ScreenKind, Screen>.Empty;
            foreach (var (name, d) in all)
                if (ScreenNames.FirstOrDefault(s => s.Name == name) is { Name: not null } known) screens = screens.SetItem(known.Kind, ToScreen(d));
                else Error("GGS006", ProjectFile, $"\"{name}\" is not a screen that games have.", "Use title, game-over or ending.");
            return screens;
        }

        private ImmutableSortedDictionary<string, Screen> ToCards(Dictionary<string, ScreenDto> all)
        {
            foreach (string id in all.Keys.Where(id => !IsValidId(id))) Error("GGS005", ProjectFile, $"\"{id}\" is not a usable name for a chapter screen.", "Use lower-case letters, digits and hyphens, starting with a letter.");
            return all.Where(c => IsValidId(c.Key)).ToImmutableSortedDictionary(c => c.Key, c => ToScreen(c.Value) with { Title = c.Value.Name ?? c.Key }, StringComparer.Ordinal);
        }

        private ImmutableSortedDictionary<string, Speaker> ToSpeakers(Dictionary<string, Speaker> all)
        {
            foreach (string id in all.Keys.Where(id => !IsValidId(id))) Error("GGS005", ProjectFile, $"\"{id}\" is not a usable name for a person.", "Use lower-case letters, digits and hyphens, starting with a letter.");
            // Someone without a name is reported by the checker.
            return all.Where(c => IsValidId(c.Key)).ToImmutableSortedDictionary(c => c.Key, c => c.Value is { Name: not null } s ? s : new Speaker("", c.Value?.Sprite, c.Value?.Voice), StringComparer.Ordinal);
        }

        private static Screen ToScreen(ScreenDto d) => new(d.Heading, d.Words ?? "", d.First ?? "", d.Second ?? "")
        {
            Room = d.Room, Music = d.Music,
            Look = d.Look is not { } l ? ScreenLook.None : new()
            {
                Frame = l.Frame ?? FrameKind.None, Box = l.Box ?? true, Palette = l.Palette, Paper = l.Paper, Ink = l.Words, Line = l.Line,
                Ornaments = l.Ornaments is not { Length: > 0 } ornaments ? [] : [.. ornaments.Select(o => new Ornament(o.Picture ?? OrnamentPicture.Star, o.X, o.Y, o.Flip ?? false, o.Sprite))],
            },
            Entries = d.Entries is not { Length: > 0 } entries ? [] : [.. entries.Select(e => new ScreenEntry(e.Text, e.Goes ?? (e.Room is null ? EntryGoes.On : EntryGoes.Room), e.Room, e.X ?? 0, e.Y ?? 0, e.Done, e.Needs))],
        };

        private ImmutableSortedDictionary<string, ImmutableArray<byte>> LoadReferences()
        {
            var found = ImmutableSortedDictionary.CreateBuilder<string, ImmutableArray<byte>>(StringComparer.Ordinal);
            string path = Path.Combine(folder, "reference");
            if (Directory.Exists(path))
                foreach (string file in Directory.GetFiles(path).Where(f => IsReferenceName(Path.GetFileName(f))))
                    try { found.Add(Path.GetFileName(file), [.. File.ReadAllBytes(file)]); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Error("GGS003", $"reference/{Path.GetFileName(file)}", e.Message); }
            return found.ToImmutable();
        }

        private T? Read<T>(string kind, string file) where T : class
        {
            try
            {
                var bytes = File.ReadAllBytes(Path.Combine(folder, file));
                if (JsonNode.Parse(bytes) is not JsonObject json)
                {
                    Error("GGS002", file, "The file should contain a JSON object.");
                    return null;
                }
                // Read untouched files from their bytes so that error messages carry real line numbers.
                bool changed = migrator.Migrate(kind, json, file);
                Migrated |= changed;
                return changed ? json.Deserialize<T>(Json) : JsonSerializer.Deserialize<T>(bytes, Json);
            }
            catch (JsonException e)
            {
                Error("GGS002", file, $"The file could not be read: {e.Message.Split(" Path:")[0]}", line: (int?)e.LineNumber + 1);
            }
            catch (ProjectException e) { Problems.Add(e.Diagnostic); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Error("GGS003", file, e.Message); }
            return null;
        }

        private ImmutableSortedDictionary<string, T> LoadAll<TDto, T>(string sub, string kind, Func<TDto, string, T?> convert)
            where TDto : class where T : class
        {
            var items = ImmutableSortedDictionary.CreateBuilder<string, T>(StringComparer.Ordinal);
            string path = Path.Combine(folder, sub);
            if (!Directory.Exists(path)) return items.ToImmutable();
            foreach (string full in Directory.GetFiles(path, "*.json").Order(StringComparer.Ordinal))
            {
                string id = Path.GetFileNameWithoutExtension(full), file = $"{sub}/{Path.GetFileName(full)}";
                if (!IsValidId(id))
                {
                    Error("GGS004", file, "File names can use lower-case letters, digits and hyphens, starting with a letter.");
                    continue;
                }
                if (Read<TDto>(kind, file) is { } dto && convert(dto, file) is { } item) items.Add(id, item);
            }
            return items.ToImmutable();
        }

        private ProjectSettings? ToSettings(ProjectDto d)
        {
            if (!DateOnly.TryParseExact(d.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                Error("GGS005", ProjectFile, $"\"{d.Date}\" is not a date like 2026-12-31.");
                return null;
            }
            return new()
            {
                Name = d.Name, Author = d.Author ?? "", Version = d.Version ?? "0.1", Date = date,
                Targets = [.. d.Targets.Distinct()], Player = new(d.Player.Sprite, d.Player.Room, d.Player.X, d.Player.Y, d.Player.Speed ?? WalkSpeed.Normal),
            };
        }

        private Palette? ToPalette(PaletteDto d, string file)
        {
            ImmutableArray<Rgb>? Parse(string[] texts, HardwareProfile hw)
            {
                if (texts.Length != HardwareProfile.ColoursPerPalette)
                {
                    Error("GGS020", file, $"The {hw.DisplayName} palette has {texts.Length} colours; it needs exactly 16.");
                    return null;
                }
                var colours = ImmutableArray.CreateBuilder<Rgb>(16);
                foreach (string text in texts)
                {
                    if (!Rgb.TryParse(text, out var c)) Error("GGS021", file, $"\"{text}\" is not a colour like #fd6 or #ffaa55.");
                    else if (!hw.CanShow(c)) Error("GGS022", file, $"{hw.DisplayName} cannot show {text}.", $"The nearest colour is {hw.Nearest(c)}.");
                    colours.Add(c);
                }
                return colours.MoveToImmutable();
            }
            return Parse(d.GameGear, HardwareProfile.GameGear) is { } gg && Parse(d.MasterSystem, HardwareProfile.MasterSystem) is { } sms
                ? new(gg, sms) : null;
        }

        /// <summary>Palette indexes for an image: taken as they are from indexed files, matched by colour otherwise.</summary>
        private (PngImage Image, byte[] Indexes)? ReadImage(string file, string image, string paletteId, ImmutableSortedDictionary<string, Palette> palettes)
        {
            if (!palettes.TryGetValue(paletteId, out var palette))
            {
                Error("GGS030", file, $"There is no palette called \"{paletteId}\".");
                return null;
            }
            if (Path.GetFileName(image) != image || !image.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                Error("GGS031", file, $"\"{image}\" should be the name of a PNG file in the same folder.");
                return null;
            }
            string imageFile = $"{Path.GetDirectoryName(file)}/{image}";
            try
            {
                var png = PngImage.Decode(File.ReadAllBytes(Path.Combine(folder, imageFile)));
                byte[] indexes;
                if (png.Indexes is not null) indexes = png.Indexes;
                else
                {
                    indexes = new byte[png.Width * png.Height];
                    for (int i = 0; i < indexes.Length; i++)
                    {
                        if (png.Rgba[i * 4 + 3] < 128) continue; // transparent is entry 0
                        var c = new Rgb(png.Rgba[i * 4], png.Rgba[i * 4 + 1], png.Rgba[i * 4 + 2]);
                        int match = palette.GameGear.IndexOf(c);
                        if (match < 0) match = palette.MasterSystem.IndexOf(c);
                        if (match < 0)
                        {
                            Error("GGS032", imageFile, $"The pixel at {i % png.Width}, {i / png.Width} is {c}, which is not in palette \"{paletteId}\".",
                                "Save the image with an indexed palette, or change the colour.");
                            return null;
                        }
                        indexes[i] = (byte)match;
                    }
                }
                int high = Array.FindIndex(indexes, v => v > 15);
                if (high >= 0)
                {
                    Error("GGS033", imageFile, $"The pixel at {high % png.Width}, {high / png.Width} uses palette entry {indexes[high]}; only 0 to 15 exist.");
                    return null;
                }
                return (png, indexes);
            }
            catch (InvalidDataException e) { Error("GGS034", imageFile, e.Message); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Error("GGS003", imageFile, e.Message); }
            return null;
        }

        private Tileset? ToTileset(TilesetDto d, string file, ImmutableSortedDictionary<string, Palette> palettes)
        {
            if (ReadImage(file, d.Image, d.Palette, palettes) is not var (png, indexes)) return null;
            if (png.Width % 8 != 0 || png.Height % 8 != 0)
            {
                Error("GGS035", file, $"The tile image is {png.Width}x{png.Height}; both sides must be multiples of 8.");
                return null;
            }
            var pictures = TileConverter.Slice(indexes, png.Width, 8, 8);
            if (d.Tiles.Length > pictures.Length)
            {
                Error("GGS036", file, $"{d.Tiles.Length} tiles are described but the image only holds {pictures.Length}.");
                return null;
            }
            var names = new HashSet<string>();
            foreach (string name in d.Tiles.Select(t => t.Name).OfType<string>())
                if (!IsValidId(name)) Error("GGS037", file, $"\"{name}\" is not a usable tile name.", "Use lower-case letters, digits and hyphens.");
                else if (!names.Add(name)) Error("GGS038", file, $"Two tiles are called \"{name}\".");
            // A set that does not fill its last row leaves blank squares in the image, which are not tiles.
            int count = pictures.Length;
            while (count > Math.Max(1, d.Tiles.Length) && pictures[count - 1].All(v => v == 0)) count--;
            var set = new Tileset(d.Image, d.Palette, png.Width / 8,
                [.. pictures.Take(count).Select((p, i) => new Tile(d.Tiles.ElementAtOrDefault(i)?.Name, d.Tiles.ElementAtOrDefault(i)?.Solid ?? false, p) { Ledge = d.Tiles.ElementAtOrDefault(i)?.Ledge ?? false, Frames = d.Tiles.ElementAtOrDefault(i)?.Pictures ?? 1, Pace = d.Tiles.ElementAtOrDefault(i)?.Pace ?? Pace.Normal })]);
            return d.Groups is null ? set : set with { Groups = [.. d.Groups.Select(g => ToGroup(g, file, set)).OfType<TileGroup>()] };
        }

        private TileGroup? ToGroup(GroupDto g, string file, Tileset set)
        {
            var rows = g.Tiles.Select(r => r.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToArray();
            int width = rows.Length == 0 ? 0 : rows[0].Length;
            if (width is 0 or > HardwareProfile.MapColumns || rows.Length > HardwareProfile.MapRows || rows.Any(r => r.Length != width)
                || g.Solid is { } solid && (solid.Length != rows.Length || solid.Any(r => r.Length != width || r.Any(c => c is not ('#' or 'o' or '.')))))
            {
                Error("GGS039", file, $"The group \"{g.Name}\" does not have rows of the same length.", "Write one line for each row of tiles, with a space between the tiles.");
                return null;
            }
            var cells = new List<Cell>();
            foreach (string text in rows.SelectMany(r => r))
                if (FindTile(set, text) is { } cell) cells.Add(cell);
                else { Error("GGS039", file, $"The group \"{g.Name}\" names the tile \"{text}\", which is not in the set."); return null; }
            return new(g.Name, width, rows.Length, [.. cells], g.Solid is null ? [.. new bool?[cells.Count]] : [.. g.Solid.SelectMany(r => r).Select(c => c switch { '#' => true, 'o' => false, _ => (bool?)null })]) { Joins = (g.Joins ?? false) && Editing.Joining.CanShow(width, rows.Length) };
        }

        private Sprite? ToSprite(SpriteDto d, string file, ImmutableSortedDictionary<string, Palette> palettes)
        {
            if (ReadImage(file, d.Image, d.Palette, palettes) is not var (png, indexes)) return null;
            if (d.FrameWidth is < 8 or > 32 || d.FrameHeight is < 16 or > 32 || d.FrameWidth % 8 != 0 || d.FrameHeight % 16 != 0)
            {
                Error("GGS040", file, $"Frames of {d.FrameWidth}x{d.FrameHeight} are not supported.", "Use 8, 16, 24 or 32 wide and 16 or 32 high.");
                return null;
            }
            if (png.Width % d.FrameWidth != 0 || png.Height % d.FrameHeight != 0)
            {
                Error("GGS041", file, $"The image is {png.Width}x{png.Height}, which does not divide into {d.FrameWidth}x{d.FrameHeight} frames.");
                return null;
            }
            var frames = TileConverter.Slice(indexes, png.Width, d.FrameWidth, d.FrameHeight);
            var animations = ImmutableSortedDictionary.CreateBuilder<string, ImmutableArray<Cell>>(StringComparer.Ordinal);
            foreach (var (name, list) in d.Animations)
            {
                var cells = new List<Cell>();
                foreach (string text in list)
                    if (ParseCell(text, frames.Length, null) is { } cell) cells.Add(cell);
                    else Error("GGS042", file, $"Animation \"{name}\" uses frame \"{text}\", which does not exist.", $"Frames run from #0 to #{frames.Length - 1}.");
                if (list.Length == 0) Error("GGS043", file, $"Animation \"{name}\" has no frames.");
                animations[name] = [.. cells];
            }
            return new(d.Image, d.Palette, d.FrameWidth, d.FrameHeight, frames, animations.ToImmutable());
        }

        /// <summary>An imported tune beside its JSON file, checked so that nothing later can trip over it.</summary>
        private ImmutableArray<byte>? ReadRecording(string file, string name)
        {
            string path = $"{Path.GetDirectoryName(file)}/{name}";
            if (Path.GetFileName(name) != name || !name.EndsWith(".psg", StringComparison.OrdinalIgnoreCase))
            {
                Error("GGS070", file, $"\"{name}\" should be the name of a PSG file in the same folder.");
                return null;
            }
            try
            {
                var bytes = File.ReadAllBytes(Path.Combine(folder, path));
                PsgCode.Decode(bytes);
                return [.. bytes];
            }
            catch (InvalidDataException e) { Error("GGS071", path, e.Message); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Error("GGS003", path, e.Message); }
            return null;
        }

        private Song? ToSong(SongDto d, string file)
        {
            if (d.Recording is not null) return ReadRecording(file, d.Recording) is { } tune ? new(d.Name) { Recording = tune, LoopTo = d.LoopTo } : null;
            var patterns = ImmutableArray.CreateBuilder<Pattern>();
            foreach (var rows in d.Patterns ?? [])
            {
                var cells = ImmutableArray.CreateBuilder<NoteCell>(rows.Length * Pattern.Channels);
                for (int r = 0; r < rows.Length; r++)
                {
                    var parts = rows[r].Split('|');
                    for (int c = 0; c < Pattern.Channels; c++)
                    {
                        var cell = parts.Length == Pattern.Channels ? NoteCell.Parse(parts[c], c) : null;
                        if (cell is null)
                        {
                            Error("GGS072", file, $"Pattern {patterns.Count}, row {r} is \"{rows[r]}\", which is not four notes.", "Write each note like \"C-4 0 F\", with \"|\" between them.");
                            return null;
                        }
                        cells.Add(cell.Value);
                    }
                }
                patterns.Add(new(cells.ToImmutable()));
            }
            return new(d.Name)
            {
                Speed = d.Speed ?? 8, LoopTo = d.LoopTo, Order = [.. d.Order ?? []], Patterns = patterns.ToImmutable(),
                Instruments = [.. (d.Instruments ?? []).Select(i => new Instrument(i.Name, [.. i.Volume]) { Arpeggio = [.. i.Arpeggio ?? []], Vibrato = i.Vibrato, Slide = i.Slide })],
            };
        }

        private SoundEffect? ToSound(SoundDto d, string file)
        {
            if (d.Recording is not null) return ReadRecording(file, d.Recording) is { } tune ? new(d.Name) { Recording = tune } : null;
            if (d.Settings is not { } s) { Error("GGS073", file, "The sound has neither settings nor a recording."); return null; }
            return new(d.Name) { Kind = s.Kind, Length = s.Length, Volume = s.Volume, From = s.From, To = s.To, Rise = s.Rise, Fade = s.Fade, Vibrato = s.Vibrato, Jump = s.Jump, Times = s.Times };
        }

        private Room? ToRoom(RoomDto d, string file, ImmutableSortedDictionary<string, Tileset> tilesets)
        {
            if (!tilesets.TryGetValue(d.Tileset, out var tileset))
            {
                Error("GGS050", file, $"There is no tileset called \"{d.Tileset}\".");
                return null;
            }
            int before = Problems.Count;
            int height = d.Tiles.Length, width = height == 0 ? 0 : d.Tiles[0].Length;
            int most = Room.MostColumns(d.Side ?? false);
            if (width < 1 || width > most || height is < 1 or > HardwareProfile.MapRows)
            {
                Error("GGS051", file, $"The room is {width}x{height} tiles; it can be at most {most}x{HardwareProfile.MapRows}.", width > most && d.Side != true ? "Only a room seen from the side can be longer." : null);
                return null;
            }
            var names = tileset.Tiles.Select((t, i) => (t.Name, i)).Where(t => t.Name is not null).ToDictionary(t => t.Name!, t => t.i);
            var legend = ImmutableDictionary.CreateBuilder<char, Cell>();
            foreach (var (symbol, text) in d.Legend)
                if (symbol.Length != 1) Error("GGS052", file, $"Legend entry \"{symbol}\" should be a single character.");
                else if (ParseCell(text, tileset.Tiles.Length, names) is { } cell) legend[symbol[0]] = cell;
                else Error("GGS053", file, $"Legend entry \"{symbol}\" names \"{text}\", which is not in tileset \"{d.Tileset}\".");

            var tiles = ImmutableArray.CreateBuilder<Cell>(width * height);
            for (int y = 0; y < height; y++)
            {
                if (d.Tiles[y].Length != width)
                {
                    Error("GGS054", file, $"Row {y + 1} is {d.Tiles[y].Length} tiles wide, but row 1 is {width}.");
                    return null;
                }
                foreach (char c in d.Tiles[y])
                {
                    if (!legend.TryGetValue(c, out var cell))
                    {
                        Error("GGS055", file, $"Row {y + 1} uses \"{c}\", which is not in the legend.");
                        return null;
                    }
                    tiles.Add(cell);
                }
            }
            ImmutableArray<bool?> solid = [];
            if (d.Solid is not null)
            {
                if (d.Solid.Length != height || d.Solid.Any(r => r.Length != width || r.Any(c => c is not ('.' or '#' or 'o'))))
                {
                    Error("GGS056", file, "The \"solid\" rows must match the room size and use only . (as the tile), # (solid) and o (open).");
                    return null;
                }
                solid = [.. d.Solid.SelectMany(r => r).Select(c => c switch { '#' => true, 'o' => (bool?)false, _ => null })];
            }
            return Problems.Count > before ? null : new()
            {
                Name = d.Name, Tileset = d.Tileset, Width = width, Height = height, Tiles = tiles.MoveToImmutable(), Solid = solid,
                Exits = [.. (d.Exits ?? []).Select(e => new RoomExit(e.X, e.Y, e.Width, e.Height, e.To, e.ToX, e.ToY))],
                Objects = [.. (d.Objects ?? []).Select(o => new PlacedObject(o.Name, o.Kind, o.X, o.Y) { Path = [.. o.Path ?? []] })], Triggers = [.. d.Triggers ?? []],
                Legend = legend.ToImmutable(), Position = d.Map, Music = d.Music, Side = d.Side ?? false,
                Reference = d.Reference is not { } r ? null : new(r.Image)
                {
                    Opacity = Math.Clamp(r.Opacity, 0, 100), Scale = Math.Clamp(r.Scale, 1, 1000), X = r.X, Y = r.Y,
                    CropLeft = Crop(r.Crop, 0), CropTop = Crop(r.Crop, 1), CropRight = Crop(r.Crop, 2), CropBottom = Crop(r.Crop, 3),
                    Visible = r.Visible, Locked = r.Locked, Snap = r.Snap, Under = r.Under,
                },
            };

            static double Crop(double[]? crop, int side) => crop is { Length: 4 } ? Math.Clamp(crop[side], 0, 0.95) : 0;
        }
    }

    /// <summary>The user's C files, by name without the ending. Read again before each build, since any editor may change them.</summary>
    public static ImmutableSortedDictionary<string, string> ReadScripts(string folder)
    {
        string path = Path.Combine(folder, "scripts");
        return !Directory.Exists(path) ? ImmutableSortedDictionary<string, string>.Empty
            : Directory.GetFiles(path, "*.c").Where(f => IsValidId(Path.GetFileNameWithoutExtension(f)))
                .ToImmutableSortedDictionary(f => Path.GetFileNameWithoutExtension(f)!, File.ReadAllText, StringComparer.Ordinal);
    }

    /// <summary>A tile by its name or number, as written in room files and events.</summary>
    public static Cell? FindTile(Tileset set, string text) =>
        ParseCell(text, set.Tiles.Length, set.Tiles.Select((t, i) => (t.Name, i)).Where(t => t.Name is not null).ToDictionary(t => t.Name!, t => t.i));

    /// <summary>Reads "wall", "#12" or a mirrored form such as "wall:x" or "#12:xy".</summary>
    internal static Cell? ParseCell(string text, int count, IReadOnlyDictionary<string, int>? names)
    {
        var parts = text.Split(':');
        if (parts.Length > 2 || parts.Length == 2 && parts[1] is not ("x" or "y" or "xy")) return null;
        int index;
        if (parts[0].StartsWith('#'))
        {
            if (!int.TryParse(parts[0].AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out index)) return null;
        }
        else if (names is null || !names.TryGetValue(parts[0], out index)) return null;
        if (index >= count) return null;
        string flips = parts.Length == 2 ? parts[1] : "";
        return new(index, flips.Contains('x'), flips.Contains('y'));
    }

    // ---- Saving

    /// <summary>Every file that makes up the project, as text or image bytes, keyed by path with forward slashes.</summary>
    public static ImmutableSortedDictionary<string, byte[]> ToFiles(Project project)
    {
        var files = ImmutableSortedDictionary.CreateBuilder<string, byte[]>(StringComparer.Ordinal);
        void Add<T>(string path, T dto) => files[path] = [.. JsonSerializer.SerializeToUtf8Bytes(dto, Json), (byte)'\n'];
        const int f = Migrator.CurrentFormat;

        var s = project.Settings;
        Add(ProjectFile, new ProjectDto(f, s.Name, s.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            [.. s.Targets], new(s.Player.Sprite, s.Player.Room, s.Player.X, s.Player.Y, s.Player.Speed == WalkSpeed.Normal ? null : s.Player.Speed), s.Author, s.Version,
            project.Variables.IsEmpty ? null : project.Variables.ToDictionary(v => v.Name, v => v.Start),
            project.Health, project.Hud.IsEmpty ? null : [.. project.Hud],
            project.Screens.IsEmpty ? null : project.Screens.ToDictionary(x => ScreenNames.First(n => n.Kind == x.Key).Name, x => ToDto(x.Value)),
            project.Cards.IsEmpty ? null : project.Cards.ToDictionary(x => x.Key, x => ToDto(x.Value)),
            project.Speakers.IsEmpty ? null : project.Speakers.ToDictionary(), project.WordPace == WordPace.Quick ? null : project.WordPace, project.Fades ? null : false,
            project.Attack is { } a ? new(a.Way, a.Sprite, a.Button, a.Strength, a.Sound, a.Needs, a.UsesUp ? true : null) : null,
            project.Jump == new PlayerJump() ? null : new(project.Jump.Button, project.Jump.Height, project.Jump.Sound)));
        foreach (var (id, p) in project.Palettes)
            Add($"palettes/{id}.json", new PaletteDto(f, [.. p.GameGear.Select(c => c.ToShortString())], [.. p.MasterSystem.Select(c => c.ToString())]));
        foreach (var (id, t) in project.Tilesets)
        {
            int described = t.Tiles.Length;
            if (!t.Tiles[^1].Pixels.All(v => v == 0)) while (described > 0 && t.Tiles[described - 1] is { Name: null, Solid: false, Ledge: false, Frames: 1 }) described--;
            Add($"tiles/{id}.json", new TilesetDto(f, t.Image, t.Palette,
                [.. t.Tiles.Take(described).Select(x => new TileDto(x.Name, x.Solid ? true : null, x.Frames > 1 ? x.Frames : null, x.Frames > 1 && x.Pace != Pace.Normal ? x.Pace : null, x.Ledge ? true : null))],
                t.Groups.IsDefaultOrEmpty ? null : [.. t.Groups.Select(g => ToDto(g, t))], NullIfEmpty(t.Folder)));
            files[$"tiles/{t.Image}"] = DrawSheet([.. t.Tiles.Select(x => x.Pixels)], 8, 8, t.Columns, project.Palettes[t.Palette]);
        }
        foreach (var (id, sprite) in project.Sprites)
        {
            Add($"sprites/{id}.json", new SpriteDto(f, sprite.Image, sprite.Palette, sprite.FrameWidth, sprite.FrameHeight,
                sprite.Animations.ToDictionary(a => a.Key, a => a.Value.Select(c => $"#{c.Index}{c.Suffix}").ToArray()), NullIfEmpty(sprite.Folder)));
            files[$"sprites/{sprite.Image}"] = DrawSheet(sprite.Frames, sprite.FrameWidth, sprite.FrameHeight, sprite.Frames.Length, project.Palettes[sprite.Palette]);
        }
        foreach (var (id, o) in project.Objects) Add($"objects/{id}.json", new ObjectDto(f, o.Name, o.Sprite, o.Solid, o.Pushable,
            o.Moves == Movement.None ? null : new(o.Moves, o.Pace, o.Sight),
            o.Touch == TouchAction.None ? null : new(o.Touch, NullIfEmpty(o.Counter), o.Amount, o.Sound, o.Returns ? true : null),
            o is { Strength: 0, Leaves: null, BeatenSound: null, StaysBeaten: false } ? null : new(o.Strength, o.Leaves, o.BeatenSound, o.StaysBeaten ? true : null),
            o.Shot is { } shot ? new(shot, o.ShotSound, o.Sight) : null));
        foreach (var (id, e) in project.Events)
            Add($"events/{id}.json", new EventsDto(f, e.Name, [.. e.Rules.Select(r => new RuleDto(ToDto(r.When), [.. r.Then.Select(ToDto)], r.If.IsEmpty ? null : [.. r.If.Select(ToDto)]))], e.Room, NullIfEmpty(e.Folder)));
        foreach (var (id, song) in project.Songs)
        {
            string? file = song.IsRecording ? $"{id}.psg" : null;
            if (file is not null) files[$"music/{file}"] = [.. song.Recording];
            Add($"music/{id}.json", file is not null ? new SongDto(f, song.Name, song.LoopTo, file, Folder: NullIfEmpty(song.Folder))
                : new SongDto(f, song.Name, song.LoopTo, null, song.Speed, [.. song.Order],
                    [.. song.Instruments.Select(i => new InstrumentDto(i.Name, [.. i.Volume], i.Arpeggio.IsEmpty ? null : [.. i.Arpeggio], i.Vibrato, i.Slide))],
                    [.. song.Patterns.Select(p => Enumerable.Range(0, p.Rows).Select(r => string.Join(" | ", Enumerable.Range(0, Pattern.Channels).Select(c => p[r, c].ToString()))).ToArray())], NullIfEmpty(song.Folder)));
        }
        foreach (var (id, e) in project.Sounds)
        {
            string? file = e.IsRecording ? $"{id}.psg" : null;
            if (file is not null) files[$"sounds/{file}"] = [.. e.Recording];
            Add($"sounds/{id}.json", new SoundDto(f, e.Name, file, file is not null ? null : new(e.Kind, e.Length, e.Volume, e.From, e.To, e.Rise, e.Fade, e.Vibrato, e.Jump, e.Times), NullIfEmpty(e.Folder)));
        }
        foreach (var (id, room) in project.Rooms) Add($"rooms/{id}.json", ToDto(room, project.Tilesets[room.Tileset]));
        // A picture that no room shows any more is not worth keeping in the project.
        foreach (string name in project.Rooms.Values.Select(r => r.Reference?.Image).OfType<string>().Distinct())
            if (project.References.TryGetValue(name, out var picture)) files[$"reference/{name}"] = [.. picture];
        return files.ToImmutable();
    }

    private static byte[] DrawSheet(ImmutableArray<ImmutableArray<byte>> cells, int w, int h, int columns, Palette palette)
    {
        int width = columns * w, height = (cells.Length + columns - 1) / columns * h;
        var pixels = new byte[width * height];
        for (int i = 0; i < cells.Length; i++)
            for (int p = 0; p < w * h; p++)
                pixels[(i / columns * h + p / w) * width + i % columns * w + p % w] = cells[i][p];
        return PngImage.EncodeIndexed(width, height, pixels, palette.GameGear);
    }

    private const string Symbols = ".#abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789~=+-*%&@!?/|<>()[]{}^_$;,:";

    private static string NameOf(Cell c, Tileset set) => (set.Tiles[c.Index].Name ?? $"#{c.Index}") + c.Suffix;

    private static GroupDto ToDto(TileGroup g, Tileset set) => new(g.Name,
        [.. Enumerable.Range(0, g.Height).Select(y => string.Join(' ', Enumerable.Range(0, g.Width).Select(x => NameOf(g.Tiles[y * g.Width + x], set))))],
        g.Solid.All(s => s is null) ? null : [.. Enumerable.Range(0, g.Height).Select(y => string.Concat(Enumerable.Range(0, g.Width).Select(x => g.Solid[y * g.Width + x] switch { true => '#', false => 'o', null => '.' })))], g.Joins ? true : null);

    private static RoomDto ToDto(Room room, Tileset tileset)
    {
        var used = room.Tiles.ToHashSet();
        var symbols = new Dictionary<Cell, char>();
        foreach (var (symbol, cell) in room.Legend.OrderBy(l => l.Key))
            if (used.Contains(cell)) symbols.TryAdd(cell, symbol);
        var taken = symbols.Values.ToHashSet();
        // Rooms with very many different tiles continue into CJK ideographs, which are one character each and always printable.
        var free = Symbols.Concat(Enumerable.Range(0x4E00, HardwareProfile.LongestLevel * HardwareProfile.MapRows).Select(i => (char)i)).Where(c => !taken.Contains(c)).GetEnumerator();
        foreach (var cell in room.Tiles)
            if (!symbols.ContainsKey(cell)) { free.MoveNext(); symbols[cell] = free.Current; }

        string[] Rows(Func<int, char> at) => [.. Enumerable.Range(0, room.Height).Select(y => string.Create(room.Width, y, (s, row) =>
        {
            for (int x = 0; x < s.Length; x++) s[x] = at(row * s.Length + x);
        }))];
        return new(Migrator.CurrentFormat, room.Name, room.Tileset,
            symbols.OrderBy(p => p.Value).ToDictionary(p => p.Value.ToString(), p => NameOf(p.Key, tileset)),
            Rows(i => symbols[room.Tiles[i]]),
            room.Solid.IsDefaultOrEmpty || room.Solid.All(v => v is null) ? null : Rows(i => room.Solid[i] switch { true => '#', false => 'o', null => '.' }),
            room.Exits.IsEmpty ? null : [.. room.Exits.Select(e => new ExitDto(e.X, e.Y, e.Width, e.Height, e.To, e.ToX, e.ToY))],
            room.Objects.IsEmpty ? null : [.. room.Objects.Select(o => new PlacedDto(o.Name, o.Kind, o.X, o.Y, o.Path.IsEmpty ? null : [.. o.Path]))],
            room.Triggers.IsEmpty ? null : [.. room.Triggers],
            room.Position,
            room.Reference is not { } r ? null : new(r.Image, r.Opacity, r.Scale, r.X, r.Y,
                r is { CropLeft: 0, CropTop: 0, CropRight: 0, CropBottom: 0 } ? null : [r.CropLeft, r.CropTop, r.CropRight, r.CropBottom],
                r.Visible, r.Locked, r.Snap, r.Under), room.Music, room.Side ? true : null);
    }

    /// <summary>Writes only the files that changed, each one complete before it replaces the old copy.</summary>
    /// <param name="previous">The last saved state, so that files of deleted items can be removed.</param>
    public static void Save(string folder, Project project, Project? previous = null)
    {
        var files = ToFiles(project);
        foreach (var (name, bytes) in files)
        {
            string path = Path.Combine(folder, name);
            if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)) continue;
            WriteAtomic(path, bytes);
        }
        if (previous is not null)
            foreach (string gone in ToFiles(previous).Keys.Except(files.Keys)) File.Delete(Path.Combine(folder, gone));
    }

    public static void WriteAtomic(string path, ReadOnlySpan<byte> bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp = path + ".tmp";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Copies the project's own files to a dated folder under .ggs before they are upgraded.</summary>
    public static string BackUp(string folder, DateTime now)
    {
        string target = Path.Combine(folder, WorkFolder, "backups", now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(folder, file);
            if (relative.Split(Path.DirectorySeparatorChar)[0] is WorkFolder or ".git") continue;
            string copy = Path.Combine(target, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
        return target;
    }
}
