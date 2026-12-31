using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Models;

/// <summary>A C file on screen. Generated files can be read but not changed.</summary>
public sealed record CodeFile(string Name, string Title, bool IsGenerated);

/// <summary>
/// The Code section. Scripts belong to the user: they are plain files in the project folder, written
/// only with what the user types here, and never over a change made in another program.
/// </summary>
public sealed class CodeEditor : ObservableObject
{
    private const string Events = "ggs_events.c", Data = "ggs_data.h";
    private readonly Studio _studio;
    private readonly DispatcherTimer _timer;
    private readonly Dictionary<string, string> _onDisk = []; // as last read or written, to notice other programs
    private readonly Dictionary<string, string> _typed = [];
    private Dictionary<string, string> _generated = [];
    private Project? _generatedFrom;
    private Task<bool>? _writing;

    public CodeEditor(Studio studio)
    {
        _studio = studio;
        _timer = new(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => { _timer!.Stop(); _ = WriteAsync(); });
        _timer.Stop();
    }

    /// <summary>Raised when another file, or other text for this file, should be shown. Carries a line to go to.</summary>
    public event Action<int?>? Show;

    public IReadOnlyList<CodeFile> Files { get; private set; } = [];
    public CodeFile? File { get; private set; }
    public bool HasNoScripts => !Files.Any(f => !f.IsGenerated);
    public string Title => File?.Title ?? "Code";
    private string Folder => Path.Combine(_studio.Folder!, "scripts");
    private string PathOf(string name) => Path.Combine(Folder, name + ".c");

    public string Text
    {
        get => File is null ? "" : File.IsGenerated ? _generated.GetValueOrDefault(File.Name, "// This appears once the events have no problems.\n") : _typed.GetValueOrDefault(File.Name) ?? _onDisk.GetValueOrDefault(File.Name, "");
        set
        {
            if (File is not { IsGenerated: false } f || value == Text) return;
            _typed[f.Name] = value;
            _timer.Stop();
            _timer.Start();
        }
    }

    /// <summary>Reads the scripts folder again.</summary>
    public void Load()
    {
        _timer.Stop();
        if (!_studio.IsOpen) { (Files, File) = ([], null); _onDisk.Clear(); _typed.Clear(); return; }
        try
        {
            var scripts = ProjectStore.ReadScripts(_studio.Folder!);
            _onDisk.Clear();
            foreach (var (name, text) in scripts) _onDisk[name] = text;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _studio.Shell.Notify($"The scripts could not be read: {e.Message}", isError: true); }
        Files = [.. _onDisk.Keys.Order(StringComparer.Ordinal).Select(n => new CodeFile(n, n + ".c", false)), new(Events, "Events, as C", true), new(Data, "Names, as C", true)];
        File = Files.FirstOrDefault(f => f == File) ?? Files[0];
        UseScripts();
        if (_studio.Section == Section.Code) Generate();
        Changed(null);
    }

    /// <summary>Lets events see the functions in the scripts. Scripts are not part of undo, so the history is not touched.</summary>
    private void UseScripts() => _studio.Session!.SetScripts(_onDisk);

    private void Changed(int? line)
    {
        OnPropertyChanged(string.Empty);
        Show?.Invoke(line);
        _studio.Touch();
    }

    private async void Generate()
    {
        var project = _studio.Project;
        if (ReferenceEquals(project, _generatedFrom)) return;
        var target = _studio.Target;
        var made = await Task.Run(() => Validator.Check(project).HasErrors() ? null : CodeGenerator.Generate(GameData.Convert(project, target)));
        if (!_studio.IsOpen || !ReferenceEquals(project, _studio.Project)) return;
        _generatedFrom = project;
        _generated = made is null ? [] : new() { [Events] = made.GetValueOrDefault(Events, ""), [Data] = made.GetValueOrDefault(Data, "") };
        if (File is { IsGenerated: true }) Changed(null);
    }

    public void Select(CodeFile file)
    {
        if (file == File) return;
        File = file;
        Changed(null);
    }

    public void Open(string name, int? line = null)
    {
        _studio.Section = Section.Code;
        if (Files.FirstOrDefault(f => f.Name == name) is not { } file) return;
        File = file;
        Changed(line);
    }

    public async Task AddAsync()
    {
        if (!await WriteAsync()) return;
        string name = ProjectEdit.NewId("script", n => System.IO.File.Exists(PathOf(n)));
        string function = name.Replace('-', '_') + "_run";
        try
        {
            Directory.CreateDirectory(Folder);
            await using var file = new StreamWriter(new FileStream(PathOf(name), FileMode.CreateNew));
            await file.WriteAsync($"#include \"ggs.h\"\n\n/* An event can run this: add the action \"Run a C script\" and choose {function}. */\nvoid {function}(void) {{\n  ggs_say(\"Hello from C.\");\n}}\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _studio.Shell.Notify($"The script could not be made: {e.Message}", isError: true); return; }
        Load();
        Open(name);
    }

    /// <summary>Writes what was typed. False means a file could not be written, and what was typed is kept.</summary>
    public async Task<bool> WriteAsync()
    {
        if (_writing is { IsCompleted: false } running) await running;
        return await (_writing = WriteTypedAsync());
    }

    private async Task<bool> WriteTypedAsync()
    {
        _timer.Stop();
        if (!_studio.IsOpen || _typed.Count == 0) return true;
        foreach (var (name, text) in _typed.ToList())
        {
            string path = PathOf(name);
            try
            {
                string now = System.IO.File.Exists(path) ? await System.IO.File.ReadAllTextAsync(path) : "";
                if (now != _onDisk.GetValueOrDefault(name, "") && now != text)
                {
                    var answer = await _studio.Shell.AskAsync($"{name}.c changed outside GGS", "Another program saved this file while you were typing here. Which one should be kept?", "Keep mine", "Keep the other");
                    if (answer == Services.Answer.Cancel) return false;
                    if (answer == Services.Answer.No) { _onDisk[name] = now; _typed.Remove(name); continue; }
                }
                Directory.CreateDirectory(Folder);
                ProjectStore.WriteAtomic(path, System.Text.Encoding.UTF8.GetBytes(text));
                _onDisk[name] = text;
                if (_typed.GetValueOrDefault(name) == text) _typed.Remove(name);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _studio.Shell.Notify($"{name}.c could not be saved: {e.Message}", isError: true);
                return false;
            }
        }
        if (_studio.IsOpen) UseScripts();
        return true;
    }

    /// <summary>What scripts can call. A test checks each name against the engine.</summary>
    public static readonly IReadOnlyList<(string Call, string Help)> Calls =
    [
        ("ggs_say(\"Words\");", "Shows words and waits for button 1."),
        ("ggs_speak(SPEAKER_NAN, \"Words\");", "The same, spoken by someone from the list of people, by their name in capitals."),
        ("ggs_ask(GGS_NOBODY, \"Open it?\", \"Yes\\nNo\")", "Asks, and gives 1 for the first answer, 2 for the second and so on. Instead of nobody, it can be someone from the list of people."),
        ("ggs_wait(60);", "Waits. 60 is one second."),
        ("ggs_vars[VAR_COUNTER]", "A variable, by its name in capitals."),
        ("ggs_set_tile(x, y, tile, solid);", "Changes one tile of the room."),
        ("ggs_objects[0].kind = KIND_CRATE;", "Turns the room's first object into another kind."),
        ("ggs_is_solid(x, y)", "1 if the tile there stops the player."),
        ("TILE_ANNEX_WATER", "A tile, by its set and name in capitals."),
        ("AREA_PORCH_PLATE", "An area's place and size, by its room and name. Use it inside the brackets of ggs_player_in."),
        ("ggs_move_object(object, x, y);", "Puts an object somewhere, in tiles."),
        ("ggs_show_object(object, 1);", "Shows an object, or hides it with 0."),
        ("ggs_player_in(x, y, w, h)", "1 when the player is in this area."),
        ("ggs_object_in(object, x, y, w, h)", "1 when an object is in this area."),
        ("ggs_player_faces(object)", "1 when the player faces an object."),
        ("ggs_hit_object(object, ggs_state.facing, 1)", "Hits an object away from the player, as often as you say. It gives 0 if that does nothing to it."),
        ("ggs_beaten", "The number of the object beaten in this frame, or 255. Its kind is in ggs_beaten_kind."),
        ("ggs_count_kind(KIND_GHOST)", "How many of a kind are left in the room."),
        ("ggs_random()", "A number from 0 to 255."),
        ("ggs_go_to(room, x, y);", "Goes to a room when the event ends."),
        ("ggs_restart_room();", "Starts this room again."),
        ("ggs_player_touches(object)", "1 when the player touches an object."),
        ("ggs_player_touches_any(KIND_CRATE)", "1 when the player touches any object of a kind."),
        ("ggs_let_object_move(object, 0);", "Makes a walking object stand still. 1 lets it go on."),
        ("ggs_walk_object(object, x, y);", "Walks an object to a place, and waits until it is there."),
        ("ggs_walk_player(x, y);", "Walks the player to a place. Walls do not stop this."),
        ("ggs_look_at(x, y);", "Moves the picture to a place in a large room. ggs_look_back(); returns to the player."),
        ("ggs_end_game();", "Shows the game over screen, or starts the room again if there is none."),
        ("ggs_show_ending();", "Shows the ending."),
        ("ggs_show_title();", "Goes back to the title screen."),
        ("if (ggs_show_card(CARD_CHAPTER_1)) return;", "Shows a chapter screen, by its short name in capitals. It gives 1 if the player chose to go somewhere else."),
        ("ggs_play_sound(SOUND_BLIP);", "Plays a sound, by its file name in capitals."),
        ("ggs_play_music(SONG_MUSIC);", "Plays music. If it is playing already, it carries on."),
        ("ggs_stop_music();", "Stops the music."),
        ("ggs_save();", "Saves the variables and the room."),
        ("ggs_has_save()", "1 when there is a saved game."),
        ("ggs_load();", "Goes back to the saved game when the event ends."),
        ("ggs_erase_save();", "Forgets the saved game."),
    ];
}
