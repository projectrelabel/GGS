namespace Ggs.Core;

/// <summary>Checks that need the whole project: references between files and things the player would get stuck on.</summary>
public static class Validator
{
    public static readonly string[] PlayerAnimations = ["down", "up", "left", "right"];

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

        foreach (var (id, room) in project.Rooms)
        {
            string file = $"rooms/{id}.json";
            if (room.Exits.Length > 255) Error("GGS120", file, "A room can have at most 255 exits.");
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
        if (project.Rooms.Count > 255) Error("GGS123", main, "A project can have at most 255 rooms.");
        return found;

        // The player covers 2x2 tiles, and only the lower row collides.
        void CheckArrival(string file, string what, Room room, int x, int y)
        {
            if (x < 0 || y < 0 || x + 2 > room.Width || y + 2 > room.Height)
                Error("GGS114", file, $"{what} outside \"{room.Name}\".", $"Use 0 to {room.Width - 2} across and 0 to {room.Height - 2} down.");
            else if (project.Tilesets.TryGetValue(room.Tileset, out var set) && (room.IsSolid(x, y + 1, set) || room.IsSolid(x + 1, y + 1, set)))
                Error("GGS115", file, $"{what} inside a solid tile in \"{room.Name}\", at {x}, {y}.", "Move it to open floor.");
        }
    }
}
