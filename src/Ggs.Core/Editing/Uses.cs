using System.Collections.Immutable;

namespace Ggs.Core.Editing;

/// <summary>What can be looked for in a project.</summary>
public enum Sought { Sprite, Tileset, Tile, Kind, Sound, Song, Variable, Room }

/// <summary>What kind of place uses it, and so what to open.</summary>
public enum UsePlace { Room, Event, Kind, Player, Screen, Person, OnScreen, Code }

/// <summary>One place that uses something.</summary>
/// <param name="Id">The room, event, kind, screen, person or script.</param>
/// <param name="Name">What the user calls that place.</param>
/// <param name="How">What it does with it, in words.</param>
/// <param name="Index">The object in the room, or the rule in the event, or -1.</param>
public sealed record Use(UsePlace Place, string Id, string Name, string How, int Index = -1);

/// <summary>Finds every place that uses something, for a look before it is changed or deleted.</summary>
public static class Uses
{
    /// <param name="tile">Which tile of the set, for <see cref="Sought.Tile"/>.</param>
    public static ImmutableArray<Use> Of(Project p, Sought what, string id, int tile = -1)
    {
        var found = ImmutableArray.CreateBuilder<Use>();
        void Room(string room, string how, int index = -1) => found.Add(new(UsePlace.Room, room, p.Rooms[room].Name, how, index));
        void Kind(string kind, string how) => found.Add(new(UsePlace.Kind, kind, p.Objects[kind].Name, how));
        void Player(string how) => found.Add(new(UsePlace.Player, "", "The player", how));
        void Show(string key, ScreenKind? kind, Screen screen, string how) => found.Add(new(UsePlace.Screen, key, kind is { } k ? Screen.Name(k) : screen.Title, how));

        var settings = p.Settings.Player;
        var screens = Screen.All(p).ToArray();
        switch (what)
        {
            case Sought.Sprite:
                if (settings.Sprite == id) Player("looks like this");
                if (p.Attack?.Sprite == id) Player(p.Attack.Way == AttackWay.Throw ? "throws it" : "swings it");
                foreach (var (k, kind) in p.Objects)
                {
                    if (kind.Sprite == id) Kind(k, "looks like this");
                    if (kind.Shot == id) Kind(k, "shoots it");
                }
                foreach (var (k, s) in p.Speakers) if (s.Sprite == id) found.Add(new(UsePlace.Person, k, s.Name, "has it as a portrait"));
                foreach (var (k, kind, s) in screens) if (s.Look.Ornaments.Count(o => o.Sprite == id) is > 0 and var n) Show(k, kind, s, n == 1 ? "has it as a decoration" : $"has it as {n} decorations");
                // What looks like it stands in rooms and is named in events.
                foreach (string k in p.Objects.Where(o => o.Value.Sprite == id).Select(o => o.Key)) Placed(k);
                break;
            case Sought.Kind:
                foreach (var (k, kind) in p.Objects) if (kind.Leaves == id) Kind(k, "leaves one behind when it is beaten");
                Placed(id);
                break;
            case Sought.Tileset:
                foreach (var (r, room) in p.Rooms) if (room.Tileset == id) Room(r, "is made of these tiles");
                break;
            case Sought.Tile:
                foreach (var (r, room) in p.Rooms) if (room.Tileset == id && room.Tiles.Count(t => t.Index == tile) is > 0 and var n) Room(r, n == 1 ? "has it once" : $"has it {n:N0} times");
                foreach (var g in p.Tilesets[id].Groups) if (g.Tiles.Any(t => t.Index == tile)) found.Add(new(UsePlace.Room, p.Rooms.FirstOrDefault(r => r.Value.Tileset == id).Key ?? "", g.Name, "is a group with it"));
                Events((e, part) => part.Is == "set-tile" && e.Room is { } at && p.Rooms.TryGetValue(at, out var room) && room.Tileset == id && ProjectStore.FindTile(p.Tilesets[id], part["tile"])?.Index == tile);
                break;
            case Sought.Sound:
                foreach (var (k, kind) in p.Objects)
                {
                    if (kind.Touch != TouchAction.None && kind.Sound == id) Kind(k, "plays it when it is touched");
                    if (kind.BeatenSound == id) Kind(k, "plays it when it is beaten");
                    if (kind.Shot is not null && kind.ShotSound == id) Kind(k, "plays it when it shoots");
                }
                if (p.Attack?.Sound == id) Player("plays it with each attack");
                if (p.Jump.Sound == id) Player("plays it with each jump");
                foreach (var (k, s) in p.Speakers) if (s.Voice == id) found.Add(new(UsePlace.Person, k, s.Name, "has it as a voice"));
                Fields(FieldType.Sound);
                break;
            case Sought.Song:
                foreach (var (r, room) in p.Rooms) if (room.Music == id) Room(r, "plays it");
                foreach (var (k, kind, s) in screens) if (s.Music == id) Show(k, kind, s, "plays it");
                Fields(FieldType.Song);
                break;
            case Sought.Variable:
                foreach (var (k, kind) in p.Objects) if (kind.Counter == id && kind.Touch is (TouchAction.Collect or TouchAction.Unlock)) Kind(k, kind.Touch == TouchAction.Collect ? "adds to it" : "uses it up");
                if (p.Health == id) Player("has it as health");
                if (p.Attack?.Needs == id) Player("needs it to attack");
                if (p.Hud.Any(h => h.Variable == id)) found.Add(new(UsePlace.OnScreen, "", "On screen in the game", "shows it"));
                foreach (var (k, kind, s) in screens) if (s.Entries.Any(e => e.Done == id || e.Needs == id)) Show(k, kind, s, "looks at it");
                Fields(FieldType.Variable);
                break;
            case Sought.Room:
                if (settings.Room == id) Player("starts here");
                foreach (var (r, room) in p.Rooms) if (r != id && room.Exits.Count(e => e.To == id) is > 0 and var n) Room(r, n == 1 ? "has an exit to it" : $"has {n} exits to it");
                foreach (var (k, kind, s) in screens) if (s.Room == id || s.Entries.Any(e => e.Room == id)) Show(k, kind, s, "goes there");
                foreach (var (e, sheet) in p.Events) if (sheet.Room == id) found.Add(new(UsePlace.Event, e, sheet.Name, "happens there"));
                Fields(FieldType.Room);
                break;
        }

        // C code names things in capitals, as the game's own files do.
        string capitals = string.Concat(id.Select(c => char.IsAsciiLetterOrDigit(c) ? char.ToUpperInvariant(c) : '_'));
        string? word = what switch
        {
            Sought.Kind => "KIND_" + capitals, Sought.Sound => "SOUND_" + capitals, Sought.Song => "SONG_" + capitals,
            Sought.Tileset => $"TILE_{capitals}_", Sought.Tile when p.Tilesets[id].Tiles[tile].Name is { } name => $"TILE_{capitals}_{string.Concat(name.Select(c => char.IsAsciiLetterOrDigit(c) ? char.ToUpperInvariant(c) : '_'))}",
            _ => null,
        };
        if (word is not null) foreach (var (name, code) in p.Scripts) if (Names(code, word)) found.Add(new(UsePlace.Code, name, name + ".c", $"names {word}"));
        return found.ToImmutable();

        void Placed(string kind)
        {
            foreach (var (r, room) in p.Rooms)
            {
                int first = room.Objects.ToList().FindIndex(o => o.Kind == kind), count = room.Objects.Count(o => o.Kind == kind);
                if (count > 0) Room(r, count == 1 ? $"has {room.Objects[first].Name}" : $"has {count}, from {room.Objects[first].Name}", first);
            }
            Events((e, part) => (EventCatalogue.Find(part.Is)?.Fields ?? []).Any(f => part[f.Name] is { Length: > 0 } v
                && (f.Type == FieldType.Kind && v == kind || f.Type == FieldType.Object && e.Room is { } at && p.Rooms.TryGetValue(at, out var room) && room.Objects.Any(o => o.Name == v && o.Kind == kind))));
        }
        void Fields(FieldType type) => Events((_, part) => (EventCatalogue.Find(part.Is)?.Fields ?? []).Any(f => f.Type == type && part[f.Name] == id));
        // One line for each rule, told by what starts it.
        void Events(Func<EventSheet, EventPart, bool> uses)
        {
            foreach (var (id, sheet) in p.Events)
                for (int i = 0; i < sheet.Rules.Length; i++)
                {
                    var rule = sheet.Rules[i];
                    if (!uses(sheet, rule.When) && !rule.If.Concat(rule.Then).Any(part => uses(sheet, part))) continue;
                    found.Add(new(UsePlace.Event, id, sheet.Name, $"when {EventCatalogue.Describe(p, rule.When)}", i));
                }
        }
    }

    /// <summary>Whether code has the word, and not only as part of a longer one. A word that ends in a line is the start of several.</summary>
    private static bool Names(string code, string word)
    {
        static bool Part(char c) => char.IsAsciiLetterOrDigit(c) || c == '_';
        for (int at = code.IndexOf(word, StringComparison.Ordinal); at >= 0; at = code.IndexOf(word, at + 1, StringComparison.Ordinal))
            if ((at == 0 || !Part(code[at - 1])) && (word[^1] == '_' || at + word.Length == code.Length || !Part(code[at + word.Length]))) return true;
        return false;
    }

    /// <summary>The first thing that differs between two states of a project, by the name the user gave it, or null when it is none in particular.</summary>
    public static string? Changed(Project before, Project after)
    {
        static string? First<T>(ImmutableSortedDictionary<string, T> a, ImmutableSortedDictionary<string, T> b, Func<string, T, string> name) where T : class
        {
            if (ReferenceEquals(a, b)) return null;
            foreach (var (id, now) in b) if (!a.TryGetValue(id, out var was) || !ReferenceEquals(was, now)) return name(id, now);
            foreach (var (id, was) in a) if (!b.ContainsKey(id)) return name(id, was);
            return null;
        }
        return First(before.Sprites, after.Sprites, (id, _) => id) ?? First(before.Tilesets, after.Tilesets, (id, _) => id) ?? First(before.Songs, after.Songs, (_, s) => s.Name)
            ?? First(before.Sounds, after.Sounds, (_, s) => s.Name) ?? First(before.Objects, after.Objects, (_, o) => o.Name) ?? First(before.Events, after.Events, (_, e) => e.Name)
            ?? First(before.Rooms, after.Rooms, (_, r) => r.Name) ?? First(before.Speakers, after.Speakers, (_, s) => s.Name) ?? First(before.Cards, after.Cards, (_, s) => s.Title);
    }
}
