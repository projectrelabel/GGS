using System.Collections.Immutable;

namespace Ggs.Core.Editing;

/// <summary>An event that works as soon as it is added. It brings the areas, objects and variables it needs, and all of it can be changed afterwards.</summary>
/// <param name="Make">Adds what the event needs to the project, and gives its rules and what the user should know.</param>
public sealed record ReadyEvent(string Name, string About, Func<ReadyEvent.Builder, ImmutableArray<EventRule>> Make)
{
    public static readonly ImmutableArray<ReadyEvent> All =
    [
        new("Words at the start", "Tells the player something the first time they come in", b =>
            [new(Of("room-starts"), [Is(b.Once("told"), 0)], [Set(b.Last, 1), Say("Welcome! Change these words to begin your story.")])]),
        new("A sign", "Can be read with button 1", b =>
            [new(Of("player-searches", ("trigger", b.Area("Sign", 2, 2))), [], [Say("A sign. Write what it says here.")])]),
        new("Someone to talk to", "Asks a question, and answers", b =>
        {
            string who = b.Person("Robin"), thing = b.Stand("Robin", who);
            return [new(Of("player-uses", ("object", thing)), [], [Of("ask", ("text", "Hello! Can I help you?"), ("who", who), ("first", "Where am I?"), ("second", "No, thanks")),
                Of("if-answer", ("answer", "1")), Say("This is where your game begins.", who), Of("if-answer", ("answer", "2")), Say("Come back any time.", who)])];
        }),
        new("Someone who comes to meet you", "A short scene: they walk up, speak, and go back", b =>
        {
            string who = b.Person("Robin"), thing = b.Stand("Robin", who, 5), met = b.Once("met");
            var (home, near) = b.Meeting(thing);
            return [new(Of("player-enters", ("trigger", b.AreaAt("Meeting", near.X, near.Y, 2, 2))), [Is(met, 0)],
                [Set(met, 1), Walk(thing, home.X < near.X ? near.X - 2 : near.X + 2, near.Y), Of("turn-player", ("way", home.X < near.X ? "left" : "right")), Say("There you are! I was looking for you.", who), Walk(thing, home.X, home.Y), Of("turn-object", ("object", thing), ("way", "down"))])];
        }),
        new("Something hidden", "Pressing button 1 here gives five coins, once", b =>
        {
            string coins = b.Count("coins"), found = b.Once("found");
            return [new(Of("player-searches", ("trigger", b.Area("Hidden", 2, 2))), [Is(found, 0)], [Set(found, 1), Sound(b, "Pick up"), Of("add", ("variable", coins), ("value", "5")), Say("You find five coins!")])];
        }),
        new("A shop", "Sells a key for five coins", b =>
        {
            string coins = b.Count("coins"), keys = b.Count("keys"), shop = b.Area("Shop", 2, 2);
            return
            [
                new(Of("player-searches", ("trigger", shop)), [Of("variable-is", ("variable", coins), ("compare", "less than"), ("value", "5"))], [Say("A key costs five coins. Come back when you have them.")]),
                new(Of("player-searches", ("trigger", shop)), [Of("variable-is", ("variable", coins), ("compare", "at least"), ("value", "5"))],
                    [Of("ask", ("text", "A key for five coins?"), ("first", "Yes"), ("second", "No")), Of("if-answer", ("answer", "1")), Of("subtract", ("variable", coins), ("value", "5")), Of("add", ("variable", keys), ("value", "1")), Sound(b, "Pick up")]),
            ];
        }),
        new("A switch that opens a gate", "Walking onto the switch takes the gate away", b =>
        {
            string gate = b.Gate(), on = b.Once("opened");
            return
            [
                new(Of("room-starts"), [Is(on, 1)], [Of("hide-object", ("object", gate))]),
                new(Of("player-enters", ("trigger", b.Area("Switch", 2, 2))), [Is(on, 0)], [Set(on, 1), Sound(b, "Door"), Of("hide-object", ("object", gate)), Say("Click! The gate opens.")]),
            ];
        }),
        new("A gate that opens after a fight", "Opens when the last enemy in the room is beaten", b =>
        {
            string gate = b.Gate(), kind = b.Enemy();
            return [new(Of("any-beaten", ("kind", kind)), [Of("none-left", ("kind", kind))], [Of("wait", ("tenths", "5")), Sound(b, "Door"), Of("hide-object", ("object", gate)), Say("The gate opens.")])];
        }),
        new("A place that heals", "Gives the player full health", b =>
        {
            var (health, full) = b.Health();
            return [new(Of("player-enters", ("trigger", b.Area("Rest", 2, 2))), [Of("variable-is", ("variable", health), ("compare", "less than"), ("value", $"{full}"))], [Set(health, full), Sound(b, "Pick up"), Say("You feel much better.")])];
        }),
        new("A place to save", "Asks, and saves the game", b =>
            [new(Of("player-searches", ("trigger", b.Area("Save", 2, 2))), [], [Of("ask", ("text", "Save the game?"), ("first", "Yes"), ("second", "No")), Of("if-answer", ("answer", "1")), Of("save"), Sound(b, "Click"), Say("Saved.")])]),
        new("The end of the game", "Shows the ending when the player gets here", b =>
        {
            b.Ending();
            return [new(Of("player-enters", ("trigger", b.Area("The end", 2, 2))), [], [Say("You made it!"), Of("ending")])];
        }),
    ];

    private static EventPart Of(string kind, params (string, string)[] values) => EventPart.Of(kind, values);
    private static EventPart Is(string variable, int value) => Of("variable-is", ("variable", variable), ("compare", "equal to"), ("value", $"{value}"));
    private static EventPart Set(string variable, int value) => Of("set", ("variable", variable), ("value", $"{value}"));
    private static EventPart Say(string text, string who = "") => Of("say", ("text", text), ("who", who));
    private static EventPart Walk(string thing, int x, int y) => Of("walk-object", ("object", thing), ("x", $"{x}"), ("y", $"{y}"));
    private static EventPart Sound(Builder b, string name) => Of("play-sound", ("sound", b.Sound(name)));

    /// <summary>Adds the event to a room.</summary>
    /// <returns>The event, and the names of what was put into the room, for the user to move to the right place.</returns>
    public (Project Project, string Event, ImmutableArray<string> Added) AddTo(Project project, string room)
    {
        var b = new Builder(project, room);
        var rules = Make(b);
        project = b.Project;
        string name = ProjectEdit.NewName(Name, project.Events.Values.Select(e => e.Name)), id = ProjectEdit.NewId(name, project.Events.ContainsKey, "event");
        return (project with { Events = project.Events.Add(id, new(name, room, rules)) }, id, [.. b.Added]);
    }

    /// <summary>Whether the room can still hold what the event brings.</summary>
    public bool Fits(Project project, string room) => AddTo(project, room).Project.Rooms[room].Objects.Length <= Validator.ObjectsPerRoom;

    /// <summary>Puts what an event needs into the project, step by step.</summary>
    public sealed class Builder(Project project, string roomId)
    {
        public Project Project { get; private set; } = project;
        public List<string> Added { get; } = [];
        /// <summary>The variable made last.</summary>
        public string Last { get; private set; } = "";
        private Room Room => Project.Rooms[roomId];

        /// <summary>A new variable that remembers that something happened.</summary>
        public string Once(string name)
        {
            Last = ProjectEdit.NewId(name, id => Project.Variables.Any(v => v.Name == id), "seen");
            Project = Project with { Variables = Project.Variables.Add(new(Last)) };
            return Last;
        }
        public string Count(string variable) { Project = ProjectEdit.Count(Project, variable); return variable; }
        public string Sound(string name) { (Project, string id) = ReadyKind.WithSound(Project, name); return id; }
        public (string Variable, int Full) Health()
        {
            Project = ProjectEdit.TurnOnHealth(Project);
            return (Project.Health!, Project.Variables.First(v => v.Name == Project.Health).Start);
        }
        public void Ending() { if (!Project.Screens.ContainsKey(ScreenKind.Ending)) Project = Project with { Screens = Project.Screens.Add(ScreenKind.Ending, Screen.Ready(ScreenKind.Ending, Project.Settings.Name)) }; }

        public string Area(string name, int w, int h) { var (x, y) = Place(); return AreaAt(name, x, y, w, h); }
        public string AreaAt(string name, int x, int y, int w, int h)
        {
            name = ProjectEdit.NewName(name, Room.Triggers.Select(t => t.Name));
            Project = Project.EditRoom(roomId, r => r with { Triggers = r.Triggers.Add(new(name, x, y, w, h)) });
            Added.Add(name);
            return name;
        }

        /// <summary>A person with the player's looks, until the user draws another.</summary>
        public string Person(string name)
        {
            if (Project.Speakers.FirstOrDefault(s => s.Value.Name == name).Key is { } known) return known;
            if (Project.Speakers.Count >= Speaker.Most) return "";
            string id = ProjectEdit.NewId(name, Project.Speakers.ContainsKey, "someone");
            Project = Project with { Speakers = Project.Speakers.Add(id, new(name) { Sprite = Project.Settings.Player.Sprite }) };
            return id;
        }
        public string Stand(string name, string who, int far = 0)
        {
            string? kind = Project.Objects.FirstOrDefault(o => o.Value.Name == name && o.Value.Solid && o.Value.Touch == TouchAction.None && o.Value.Strength == 0).Key;
            if (kind is null)
            {
                string sprite = Project.Speakers.GetValueOrDefault(who)?.Sprite ?? Project.Settings.Player.Sprite;
                kind = ProjectEdit.NewId(name, Project.Objects.ContainsKey, "person");
                Project = Project with { Objects = Project.Objects.Add(kind, new(ProjectEdit.NewName(name, Project.Objects.Values.Select(o => o.Name)), sprite)) };
            }
            return Thing(name, kind, far);
        }

        public string Gate()
        {
            const string name = "Gate";
            string? kind = Project.Objects.FirstOrDefault(o => o.Value.Name == name && o.Value.Solid && o.Value.Touch == TouchAction.None).Key;
            if (kind is null)
            {
                // It looks like the locked door, but needs no key.
                var (with, door) = ReadyKind.All.First(r => r.Name == "Locked door").AddTo(Project);
                var sprite = with.Objects[door].Sprite;
                kind = ProjectEdit.NewId(name, Project.Objects.ContainsKey, "gate");
                Project = Project with { Sprites = with.Sprites, Objects = Project.Objects.Add(kind, new(ProjectEdit.NewName(name, Project.Objects.Values.Select(o => o.Name)), sprite)) };
            }
            return Thing(name, kind);
        }

        /// <summary>The kind of an enemy in this room that can be beaten. If there is none, it brings one.</summary>
        public string Enemy()
        {
            if (Project.Attack is null) Project = ReadyKind.TurnOnAttack(Project, AttackWay.Swing);
            if (Room.Objects.Select(o => o.Kind).FirstOrDefault(k => Project.Objects[k] is { Strength: > 0 } e && (e.Touch == TouchAction.Hurt || e.Shot is not null)) is { } here) return here;
            string? kind = Project.Objects.FirstOrDefault(o => o.Value is { Strength: > 0, Touch: TouchAction.Hurt }).Key;
            if (kind is null) (Project, kind) = ReadyKind.All.First(r => r.Name == "Enemy").AddTo(Project);
            Thing(Project.Objects[kind].Name, kind, 5);
            return kind;
        }

        private string Thing(string name, string kind, int far = 0)
        {
            var (x, y) = Place(far);
            name = ProjectEdit.NewName(name, Room.Objects.Select(o => o.Name));
            Project = Project.EditRoom(roomId, r => r with { Objects = r.Objects.Add(new(name, kind, x, y)) });
            Added.Add(name);
            return name;
        }

        /// <summary>Where someone stands, and a place a few steps along the same row, for them to walk to.</summary>
        public ((int X, int Y) Home, (int X, int Y) Near) Meeting(string thing)
        {
            var o = Room.Objects.First(o => o.Name == thing);
            foreach (int step in new[] { 6, -6, 5, -5, 4, -4 })
            {
                int from = Math.Min(o.X, o.X + step), to = Math.Max(o.X, o.X + step);
                if (Enumerable.Range(from, to - from + 1).All(x => Open(x, o.Y))) return ((o.X, o.Y), (o.X + step, o.Y));
            }
            return ((o.X, o.Y), Place());
        }

        private bool Open(int x, int y) => x >= 0 && y >= 0 && x + 2 <= Room.Width && y + 2 <= Room.Height && RoomEdit.Cells(new(x, y, 2, 2)).All(c => !Room.IsSolid(c.X, c.Y, Project.Tilesets[Room.Tileset]));

        /// <summary>The open place nearest to the middle of the room where nothing is yet.</summary>
        /// <param name="far">How many tiles to stay away from where the player begins.</param>
        private (int X, int Y) Place(int far = 0)
        {
            var player = Project.Settings.Player;
            bool Clear(int x, int y, int gap) => !Room.Objects.Any(o => Math.Abs(o.X - x) < 2 + gap && Math.Abs(o.Y - y) < 2 + gap)
                && !Room.Triggers.Any(t => x < t.X + t.Width + gap && x + 2 + gap > t.X && y < t.Y + t.Height + gap && y + 2 + gap > t.Y)
                && !Room.Exits.Any(e => x < e.X + e.Width + 2 && x + 2 > e.X - 2 && y < e.Y + e.Height + 2 && y + 2 > e.Y - 2)
                && (player.Room != roomId || Math.Max(Math.Abs(player.X - x), Math.Abs(player.Y - y)) >= Math.Max(2, far));
            var all = RoomEdit.Cells(new(0, 0, Room.Width - 1, Room.Height - 1)).Where(c => Open(c.X, c.Y)).OrderBy(c => Math.Abs(c.X + 1 - Room.Width / 2) + Math.Abs(c.Y + 1 - Room.Height / 2)).ToList();
            foreach (int gap in new[] { 1, 0 })
                foreach (var c in all) if (Clear(c.X, c.Y, gap)) return (c.X, c.Y);
            return all.Count > 0 ? (all[0].X, all[0].Y) : (Math.Max(0, Room.Width / 2 - 1), Math.Max(0, Room.Height / 2 - 1));
        }
    }
}
