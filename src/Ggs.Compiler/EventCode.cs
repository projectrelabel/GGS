using System.Text;
using Ggs.Core;

namespace Ggs.Compiler;

/// <summary>Turns events into C that reads like the event: one function for each rule, with its sentences as comments.</summary>
public static class EventCode
{
    /// <summary>The C function for one rule. Breakpoints find it by this name.</summary>
    public static string RuleName(string sheet, int rule) => $"event_{GameData.C(sheet)}_rule_{rule + 1}";

    /// <summary>A file that is always there and knows which others to run, and the others, which are kept in banks.</summary>
    public static IEnumerable<(string Name, string Text)> Generate(GameData d, CodePlan plan)
    {
        var s = new StringBuilder(CodeGenerator.Banner);
        s.Append("#include \"ggs.h\"\n\nunsigned char ggs_vars[ggs_var_count];\n");
        var parts = plan.Sheets.Select((_, i) => (Number: i + 1, Bank: $"GGS_BANK({CodePlan.BankSymbol(CodePlan.EventsName(i))})")).ToList();
        foreach (var (n, _) in parts) s.Append($"void ggs_events_enter_{n}(void);\nvoid ggs_events_frame_{n}(void);\n");
        foreach (string what in new[] { "enter", "frame" })
        {
            s.Append($"\nvoid ggs_events_{what}(void) {{\n");
            foreach (var (n, bank) in parts) s.Append($"{(n > 1 ? "  if (ggs_leaving) return;\n" : "")}  ggs_far({bank}, ggs_events_{what}_{n});\n");
            s.Append("}\n");
        }
        yield return ("ggs_events.c", s.ToString());
        foreach (var (i, sheets) in plan.Sheets.Index()) yield return ($"ggs_events_{i + 1}.c", Part(d, plan, i + 1, sheets));
    }

    private static string Part(GameData d, CodePlan plan, int number, System.Collections.Immutable.ImmutableArray<string> sheets)
    {
        var project = d.Project;
        var here = sheets.Select(id => project.Events[id]).ToList();
        var functions = new StringBuilder();
        var enter = new StringBuilder();
        var frame = new StringBuilder();
        int edges = 0, timers = 0;
        bool looks = project.Events.Values.SelectMany(e => e.Rules).SelectMany(r => r.Then).Any(p => p.Is == "look-at"); // without one there is nothing to look back from

        foreach (var (id, sheet) in sheets.Zip(here))
        {
            var room = sheet.Room is null ? null : project.Rooms[sheet.Room];
            var enterHere = new StringBuilder();
            var frameHere = new StringBuilder();
            string pad = room is null ? "  " : "    ";
            string? tested = null; // by the rule before
            for (int i = 0; i < sheet.Rules.Length; i++)
            {
                var rule = sheet.Rules[i];
                string name = RuleName(id, i);
                functions.Append($"\n/* {Comment(sheet.Name)}, rule {i + 1}: when {Comment(EventCatalogue.Describe(rule.When))} */\nvoid {name}(void) {{\n");
                foreach (var part in rule.If) functions.Append($"  if (!({Condition(part)})) return;  /* if {Comment(EventCatalogue.Describe(part))} */\n");
                Steps(rule.Then);
                // The player has to be in sight again when the game goes on.
                if (rule.Then.Any(p => p.Is == "look-at") && rule.Then[^1].Is != "look-back") functions.Append("  if (!ggs_leaving) ggs_look_back();\n");
                functions.Append("}\n");

                var when = rule.When;
                void Edge(string now, bool rising)
                {
                    // Rules about the same thing are often next to each other. It is looked at once for all of them.
                    if (now == tested) frameHere.Length -= pad.Length + 2;
                    else frameHere.Append($"{pad}now = {now};\n{pad}if (now != was[{edges}]) {{\n{pad}  was[{edges++}] = now;\n");
                    tested = now;
                    frameHere.Append($"{pad}  if ({(rising ? "now" : "!now")}) {name}();\n{pad}  if (ggs_leaving) return;\n{pad}}}\n");
                }
                void If(string test)
                {
                    tested = null;
                    frameHere.Append($"{pad}if ({test}) {{\n{pad}  {name}();\n{pad}  if (ggs_leaving) return;\n{pad}}}\n");
                }
                switch (when.Is)
                {
                    case "room-starts": enterHere.Append($"{pad}{name}();\n{pad}if (ggs_leaving) return;\n"); break;
                    case "player-enters": Edge($"ggs_player_in({Area(when)})", true); break;
                    case "player-leaves": Edge($"ggs_player_in({Area(when)})", false); break;
                    case "object-enters": Edge($"ggs_object_in({Object(when)}, {Area(when)})", true); break;
                    case "object-leaves": Edge($"ggs_object_in({Object(when)}, {Area(when)})", false); break;
                    case "object-stops": Edge($"ggs_object_at({Object(when)})->steps", false); break;
                    case "player-touches": Edge($"ggs_player_touches({Object(when)})", true); break;
                    case "player-touches-any": Edge($"ggs_player_touches_any({GameData.KindName(when["kind"])})", true); break;
                    case "variable-becomes": Edge($"({Condition(when with { Is = "variable-is" })})", true); break;
                    case "object-beaten": If($"ggs_beaten == {Object(when)}"); break;
                    case "any-beaten": If($"ggs_beaten_kind == {GameData.KindName(when["kind"])}"); break;
                    case "player-uses": If($"(ggs_pressed & GGS_BUTTON_1) && ggs_player_faces({Object(when)})"); break;
                    case "player-searches": If($"(ggs_pressed & GGS_BUTTON_1) && ggs_player_in({Area(when)})"); break;
                    case "button": If($"ggs_pressed & GGS_BUTTON_{when["button"]}"); break;
                    case "timer":
                        tested = null;
                        frameHere.Append($"{pad}if (++timer[{timers}] == {when.Number("seconds") * 60}) {{\n{pad}  timer[{timers++}] = 0;\n{pad}  {name}();\n{pad}  if (ggs_leaving) return;\n{pad}}}\n");
                        break;
                    default: throw new InvalidOperationException($"No code for the event \"{when.Is}\".");
                }
            }
            foreach (var (all, its) in new[] { (enter, enterHere), (frame, frameHere) })
            {
                if (its.Length == 0) continue;
                all.Append(room is null ? $"  /* {Comment(sheet.Name)} */\n{its}" : $"  if (ggs_state.room == ROOM_{Upper(sheet.Room!)}) {{  /* {Comment(sheet.Name)} */\n{its}  }}\n");
            }

            // Each question keeps its answer, and what depends on it goes between braces.
            void Steps(System.Collections.Immutable.ImmutableArray<EventPart> then)
            {
                int asked = 0;
                bool inside = false;
                foreach (var _ in then.Where(p => p.Is == "ask")) functions.Append($"  unsigned char answer_{++asked} = 0;\n");
                asked = 0;
                for (int i = 0; i < then.Length; i++)
                {
                    var p = then[i];
                    if (EventCatalogue.IsDivider(p))
                    {
                        if (inside) functions.Append("  }\n");
                        inside = p.Is == EventCatalogue.IfAnswer;
                        if (inside) functions.Append($"  if (answer_{asked} == {p.Number("answer")}) {{  /* {Comment(EventCatalogue.Answers(then[EventCatalogue.QuestionFor(then, i)])[p.Number("answer") - 1])} */\n");
                    }
                    else if (p.Is == "ask") functions.Append($"  answer_{++asked} = ggs_ask({Who(p)}, {d.Fetch(p["text"])}, {d.Fetch(GameData.Answers(p), true)});  /* {Comment(p["text"])} */\n");
                    else functions.Append(Action(p));
                }
                if (inside) functions.Append("  }\n");
            }
            string Who(EventPart p) => p["who"].Length == 0 ? "GGS_NOBODY" : $"SPEAKER_{Upper(p["who"])}";
            string Object(EventPart p) => Index(room!.Objects.Select(o => o.Name), p["object"]);
            string Area(EventPart p) => room!.Triggers.First(t => t.Name == p["trigger"]) is var t ? $"{t.X}, {t.Y}, {t.Width}, {t.Height}" : "";
            string Condition(EventPart p) => p.Is switch
            {
                "variable-is" => $"{Variable(p)} {EventCatalogue.Comparisons.First(c => c.Words == p["compare"]).C} {p.Number("value")}",
                "player-in" => $"ggs_player_in({Area(p)})",
                "object-in" => $"ggs_object_in({Object(p)}, {Area(p)})",
                "none-left" => $"!ggs_count_kind({GameData.KindName(p["kind"])})",
                "has-save" => "ggs_has_save()",
                "chance" => $"ggs_random() < {(p.Number("percent") * 256 + 50) / 100}",
                _ => throw new InvalidOperationException($"No code for the condition \"{p.Is}\"."),
            };
            string Action(EventPart p) => p.Is switch
            {
                "set" => $"  {Variable(p)} = {p.Number("value")};\n",
                // Variables stop at 0 and 255 instead of wrapping round, which nobody expects.
                "add" => $"  {Variable(p)} = {Variable(p)} > {255 - p.Number("value")} ? 255 : {Variable(p)} + {p.Number("value")};\n",
                "subtract" => $"  {Variable(p)} = {Variable(p)} < {p.Number("value")} ? 0 : {Variable(p)} - {p.Number("value")};\n",
                "say" => p["who"].Length == 0 ? $"  ggs_say({d.Fetch(p["text"])});  /* {Comment(p["text"])} */\n" : $"  ggs_speak({Who(p)}, {d.Fetch(p["text"])});  /* {Comment(p["text"])} */\n",
                "wait" => $"  ggs_wait({p.Number("tenths") * 6});\n",
                "set-tile" => SetTile(p),
                "move-object" => $"  ggs_move_object({Object(p)}, {p.Number("x")}, {p.Number("y")});  /* {Comment(p["object"])} */\n",
                "hide-object" => $"  ggs_show_object({Object(p)}, 0);  /* {Comment(p["object"])} */\n",
                "show-object" => $"  ggs_show_object({Object(p)}, 1);  /* {Comment(p["object"])} */\n",
                "stop-object" => $"  ggs_let_object_move({Object(p)}, 0);  /* {Comment(p["object"])} */\n",
                "start-object" => $"  ggs_let_object_move({Object(p)}, 1);  /* {Comment(p["object"])} */\n",
                "walk-object" => $"  ggs_walk_object({Object(p)}, {p.Number("x")}, {p.Number("y")});  /* {Comment(p["object"])} */\n",
                "turn-object" => $"  ggs_object_at({Object(p)})->way = {EventCatalogue.Ways.IndexOf(p["way"])};  /* {Comment(p["object"])}, {p["way"]} */\n",
                "walk-player" => $"  ggs_walk_player({p.Number("x")}, {p.Number("y")});\n",
                "turn-player" => $"  ggs_state.facing = {EventCatalogue.Ways.IndexOf(p["way"])};  /* {p["way"]} */\n",
                "look-at" => $"  ggs_look_at({p.Number("x")}, {p.Number("y")});\n",
                "look-back" => looks ? "  ggs_look_back();\n" : "",
                "game-over" => "  ggs_end_game();\n",
                "ending" => "  ggs_show_ending();\n",
                "title" => "  ggs_show_title();\n",
                "go-to" => $"  ggs_go_to(ROOM_{Upper(p["room"])}, {p.Number("x")}, {p.Number("y")});\n",
                "show-screen" => $"  if (ggs_show_card(CARD_{Upper(p["screen"])})) return;\n",
                "play-sound" => $"  ggs_play_sound(SOUND_{Upper(p["sound"])});\n",
                "play-music" => $"  ggs_play_music(SONG_{Upper(p["song"])});\n",
                "stop-music" => "  ggs_stop_music();\n",
                "save" => "  ggs_save();\n",
                "load" => "  if (ggs_load()) return;\n",
                "erase-save" => "  ggs_erase_save();\n",
                "restart-room" => "  ggs_restart_room();\n",
                "script" => plan.ScriptsInBank ? $"  ggs_far(GGS_BANK({CodePlan.BankSymbol(CodePlan.Scripts)}), {p["function"]});\n" : $"  {p["function"]}();\n",
                _ => throw new InvalidOperationException($"No code for the action \"{p.Is}\"."),
            };
            string SetTile(EventPart p)
            {
                var set = project.Tilesets[room!.Tileset];
                var asked = ProjectStore.FindTile(set, p["tile"])!.Value;
                ushort entry = d.MapEntry(room.Tileset, asked);
                return $"  ggs_set_tile({p.Number("x")}, {p.Number("y")}, 0x{entry:X4}, {(set.Tiles[asked.Index].Solid ? 1 : room.Side && set.Tiles[asked.Index].Ledge ? 2 : 0)});  /* {Comment(p["tile"])} */\n";
            }
        }

        var s = new StringBuilder(CodeGenerator.Banner);
        s.Append("#include \"ggs.h\"\n/* A check can make part of a later step needless. That is no mistake. */\n#pragma disable_warning 110\n#pragma disable_warning 126\n\n");
        string code = functions.ToString();
        for (int i = 0; i < d.Said.Count; i++) if (code.Contains($", said_{i})", StringComparison.Ordinal)) s.Append($"extern const char said_{i}[];\n");
        if (edges > 0) s.Append($"static unsigned char was[{edges}];     /* what was true last frame */\n");
        if (timers > 0) s.Append($"static unsigned int timer[{timers}];    /* frames so far */\n");
        foreach (string f in here.SelectMany(e => e.Rules).SelectMany(r => r.Then).Where(p => p.Is == "script").Select(p => p["function"]).Distinct().Order(StringComparer.Ordinal))
            s.Append($"void {f}(void);\n");
        s.Append(code);
        s.Append($"\nvoid ggs_events_enter_{number}(void) {{\n");
        if (edges > 0 || timers > 0) s.Append("  unsigned char i;\n");
        if (edges > 0) s.Append($"  for (i = 0; i != {edges}; i++) was[i] = 0;\n");
        if (timers > 0) s.Append($"  for (i = 0; i != {timers}; i++) timer[i] = 0;\n");
        s.Append(enter).Append($"}}\n\nvoid ggs_events_frame_{number}(void) {{\n");
        if (edges > 0) s.Append("  unsigned char now;\n");
        return s.Append(frame).Append("}\n").ToString();

        string Variable(EventPart p) => $"VAR_{Upper(p["variable"])}";
    }

    private static string Upper(string id) => GameData.C(id).ToUpperInvariant();
    private static string Index(IEnumerable<string> names, string name) => names.ToList().IndexOf(name).ToString(System.Globalization.CultureInfo.InvariantCulture);
    /// <summary>Text that cannot end a comment early or spread it over lines.</summary>
    private static string Comment(string text) => CodeGenerator.OneLine(text);
}
