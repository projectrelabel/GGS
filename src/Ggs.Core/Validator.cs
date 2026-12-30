using Ggs.Core.Sound;

namespace Ggs.Core;

/// <summary>Checks that need the whole project: references between files and things the player would get stuck on.</summary>
public static class Validator
{
    public static readonly string[] PlayerAnimations = ["down", "up", "left", "right"];

    /// <summary>The engine keeps this many objects moving at once.</summary>
    public const int ObjectsPerRoom = 16;

    public static List<Diagnostic> Check(Project project)
    {
        var found = new List<Diagnostic>();
        void Error(string code, string file, string message, string? fix = null) => found.Add(new(Severity.Error, code, message, file, Fix: fix));
        const string main = ProjectStore.ProjectFile;
        var s = project.Settings;

        if (s.Targets.IsEmpty) Error("GGS100", main, "Choose at least one console to build for.");
        if (s.Version.Split('.') is not [var major, var minor] || !byte.TryParse(major, out byte a) || !byte.TryParse(minor, out byte b) || a > 99 || b > 99)
            Error("GGS101", main, $"Version \"{s.Version}\" should be two numbers from 0 to 99, such as 0.1.");
        if (s.Date.Year is < 1985 or > 2099) Error("GGS102", main, "The release date is outside the range the ROM header can hold.");
        foreach (var (label, text) in new[] { ("name", s.Name), ("author", s.Author) })
            if (text.Length > 64 || text.Any(char.IsControl)) Error("GGS103", main, $"The {label} must be a single line of at most 64 characters.");
        if (string.IsNullOrWhiteSpace(s.Name)) Error("GGS104", main, "The project needs a name.");

        if (!project.Sprites.TryGetValue(s.Player.Sprite, out var sprite)) Error("GGS110", main, $"There is no sprite called \"{s.Player.Sprite}\" for the player.");
        else
        {
            string file = $"sprites/{s.Player.Sprite}.json";
            if (sprite.FrameWidth != 16 || sprite.FrameHeight != 16) Error("GGS111", file, "The player sprite must be 16x16.");
            foreach (string name in PlayerAnimations)
                if (!sprite.Animations.ContainsKey(name)) Error("GGS112", file, $"The player sprite needs an animation called \"{name}\".");
        }

        if (!project.Rooms.TryGetValue(s.Player.Room, out var start)) Error("GGS113", main, $"There is no room called \"{s.Player.Room}\" to start in.");
        else CheckArrival(main, "The player starts", start, s.Player.X, s.Player.Y);

        foreach (var (id, kind) in project.Objects)
        {
            string file = $"objects/{id}.json";
            if (!project.Sprites.TryGetValue(kind.Sprite, out var look)) { Error("GGS130", file, $"\"{kind.Name}\" uses the sprite \"{kind.Sprite}\", which does not exist."); continue; }
            if (look.FrameWidth != 16 || look.FrameHeight != 16) Error("GGS131", file, $"\"{kind.Name}\" needs a 16x16 sprite.");
            if (look.Animations.IsEmpty) Error("GGS132", $"sprites/{kind.Sprite}.json", $"The sprite for \"{kind.Name}\" needs an animation.");
            if (sprite is not null && look.Palette != sprite.Palette)
                Error("GGS133", file, $"\"{kind.Name}\" uses palette \"{look.Palette}\", but the player uses \"{sprite.Palette}\". All sprites share one palette.", "Give both sprites the same palette.");
        }

        foreach (var (id, room) in project.Rooms)
        {
            string file = $"rooms/{id}.json";
            if (room.Exits.Length > 255) Error("GGS120", file, "A room can have at most 255 exits.");
            CheckObjects(file, room);
            foreach (var t in room.Triggers)
            {
                if (t.X < 0 || t.Y < 0 || t.Width < 1 || t.Height < 1 || t.X + t.Width > room.Width || t.Y + t.Height > room.Height) Error("GGS146", file, $"The area \"{t.Name}\" reaches outside \"{room.Name}\".");
                if (room.Triggers.First(o => o.Name == t.Name) != t) Error("GGS147", file, $"Two areas in \"{room.Name}\" are called \"{t.Name}\".", "Rename one of them.");
            }
            foreach (var e in room.Exits)
            {
                if (e.X < 0 || e.Y < 0 || e.Width < 1 || e.Height < 1 || e.X + e.Width > room.Width || e.Y + e.Height > room.Height)
                    Error("GGS121", file, $"The exit at {e.X}, {e.Y} reaches outside the room.");
                if (!project.Rooms.TryGetValue(e.To, out var to)) { Error("GGS122", file, $"The exit at {e.X}, {e.Y} leads to \"{e.To}\", which does not exist."); continue; }
                CheckArrival(file, $"The exit at {e.X}, {e.Y} arrives", to, e.ToX, e.ToY);
                // The same cell the engine tests. Landing on another exit would bounce the player straight out again.
                int cellX = e.ToX == 0 ? 0 : e.ToX + 1, cellY = e.ToY == 0 ? 0 : e.ToY + 1;
                if (to.Exits.Any(o => cellX >= o.X && cellX < o.X + o.Width && cellY >= o.Y && cellY < o.Y + o.Height))
                    Error("GGS124", file, $"The exit at {e.X}, {e.Y} puts the player on another exit in \"{to.Name}\".", "Move the arrival point away from that exit.");
            }
        }
        foreach (var (id, room) in project.Rooms)
            if (room.Music is { } music && music != Room.Silence && !project.Songs.ContainsKey(music)) Error("GGS125", $"rooms/{id}.json", $"\"{room.Name}\" plays the music \"{music}\", which does not exist.");
        if (project.Songs.ContainsKey(Room.Silence)) Error("GGS126", $"music/{Room.Silence}.json", $"No music can be called \"{Room.Silence}\", because rooms use that word for silence.");
        foreach (var (id, song) in project.Songs) CheckSong($"music/{id}.json", song);
        foreach (var (id, e) in project.Sounds)
        {
            string file = $"sounds/{id}.json";
            if (e.IsRecording) continue;
            if (e.Length < 1 || e.Times < 1 || e.Length * e.Times > SoundEffect.Longest) Error("GGS170", file, $"\"{e.Name}\" must last between 1 and {SoundEffect.Longest} frames in all.");
            if (e.Volume is < 0 or > 15 || e.Rise < 0 || e.Fade < 0 || Math.Abs(e.Jump) > 48 || e.Vibrato is < 0 or > 50
                || e.From is < NoteCell.Lowest or > NoteCell.Highest || e.To is < NoteCell.Lowest or > NoteCell.Highest)
                Error("GGS171", file, $"\"{e.Name}\" has a setting outside what the sound chip can do.");
        }
        void CheckSong(string file, Song song)
        {
            if (song.IsRecording) return;
            if (song.Speed is < 1 or > 60) Error("GGS172", file, $"\"{song.Name}\" has a speed of {song.Speed}; it must be from 1 to 60.");
            if (song.Order.IsEmpty || song.Order.Length > 128 || song.Order.Any(o => o < 0 || o >= song.Patterns.Length)) Error("GGS173", file, $"\"{song.Name}\" plays patterns that do not exist, or none at all.");
            else if (song.LoopTo is { } to && (to < 0 || to >= song.Order.Length)) Error("GGS173", file, $"\"{song.Name}\" goes back to a place that does not exist.");
            if (song.Patterns.Any(p => p.Rows is < 1 or > 64)) Error("GGS174", file, $"A pattern in \"{song.Name}\" is longer than 64 rows, or empty.");
            if (song.Instruments.Length is < 1 or > 16) Error("GGS175", file, $"\"{song.Name}\" needs from 1 to 16 instruments.");
            foreach (var i in song.Instruments)
                if (i.Volume.Length > 64 || i.Volume.Any(v => v is < 0 or > 15) || i.Arpeggio.Length > 16 || i.Arpeggio.Any(a => Math.Abs(a) > 48) || i.Vibrato is < 0 or > 50 || Math.Abs(i.Slide) > 100)
                    Error("GGS176", file, $"The instrument \"{i.Name}\" has a setting outside what the sound chip can do.");
        }
        if (project.Rooms.Count > 255) Error("GGS123", main, "A project can have at most 255 rooms.");
        foreach (var group in project.Variables.GroupBy(v => v.Name))
        {
            if (!ProjectStore.IsValidId(group.Key)) Error("GGS160", main, $"\"{group.Key}\" is not a usable variable name.", "Use lower-case letters, digits and hyphens, starting with a letter.");
            if (group.Count() > 1) Error("GGS161", main, $"Two variables are called \"{group.Key}\".");
        }
        if (project.Variables.Length > 255) Error("GGS162", main, "A project can have at most 255 variables.");
        EventCatalogue.Check(project, found);
        return found;

        void CheckObjects(string file, Room room)
        {
            if (room.Objects.Length > ObjectsPerRoom) Error("GGS140", file, $"\"{room.Name}\" has {room.Objects.Length} objects; at most {ObjectsPerRoom} fit in a room.");
            if (!project.Tilesets.TryGetValue(room.Tileset, out var set)) return;
            for (int i = 0; i < room.Objects.Length; i++)
            {
                var o = room.Objects[i];
                if (!project.Objects.TryGetValue(o.Kind, out var kind)) { Error("GGS141", file, $"\"{o.Name}\" is a \"{o.Kind}\", which does not exist."); continue; }
                if (room.Objects.Take(i).Any(p => p.Name == o.Name)) Error("GGS142", file, $"Two objects in \"{room.Name}\" are called \"{o.Name}\".", "Rename one of them.");
                if (o.X < 0 || o.Y < 0 || o.X + 2 > room.Width || o.Y + 2 > room.Height) { Error("GGS143", file, $"\"{o.Name}\" is outside \"{room.Name}\"."); continue; }
                if (!kind.Solid) continue;
                if (kind.Pushable && RoomArea(o).Any(c => room.IsSolid(c.X, c.Y, set)))
                    Error("GGS144", file, $"\"{o.Name}\" is inside a solid tile in \"{room.Name}\", so it could never move.", "Move it to open floor.");
                if (room.Objects.Take(i).Any(p => project.Objects.TryGetValue(p.Kind, out var k) && k.Solid && Math.Abs(p.X - o.X) < 2 && Math.Abs(p.Y - o.Y) < 2))
                    Error("GGS145", file, $"\"{o.Name}\" overlaps another solid object in \"{room.Name}\".", "Move them apart.");
            }
        }

        static IEnumerable<(int X, int Y)> RoomArea(PlacedObject o) => [(o.X, o.Y), (o.X + 1, o.Y), (o.X, o.Y + 1), (o.X + 1, o.Y + 1)];

        void CheckArrival(string file, string what, Room room, int x, int y) => Validator.CheckArrival(project, found, file, what, room, x, y);
    }

    /// <summary>The player covers 2x2 tiles, and only the lower row collides.</summary>
    internal static void CheckArrival(Project project, List<Diagnostic> found, string file, string what, Room room, int x, int y)
    {
        void Error(string code, string file, string message, string? fix = null) => found.Add(new(Severity.Error, code, message, file, Fix: fix));
        if (x < 0 || y < 0 || x + 2 > room.Width || y + 2 > room.Height)
            Error("GGS114", file, $"{what} outside \"{room.Name}\".", $"Use 0 to {room.Width - 2} across and 0 to {room.Height - 2} down.");
        else if (project.Tilesets.TryGetValue(room.Tileset, out var set) && (room.IsSolid(x, y + 1, set) || room.IsSolid(x + 1, y + 1, set)))
            Error("GGS115", file, $"{what} inside a solid tile in \"{room.Name}\", at {x}, {y}.", "Move it to open floor.");
        else if (room.Objects.FirstOrDefault(o => project.Objects.TryGetValue(o.Kind, out var k) && k.Solid && Math.Abs(o.X - x) < 2 && o.Y <= y + 1 && o.Y + 1 >= y + 1) is { } inTheWay)
            Error("GGS116", file, $"{what} inside \"{inTheWay.Name}\" in \"{room.Name}\", at {x}, {y}.", "Move one of them.");
    }
}
