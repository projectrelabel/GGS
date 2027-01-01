using System.Collections.Immutable;
using Avalonia.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Ggs.App.Services;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Core.Editing;
using Ggs.Emulation;

namespace Ggs.App.Models;

public enum Section { Rooms, Sprites, Events, Music, Screens, Code, Build }

/// <summary>The open project and everything that can be done with it as a whole.</summary>
public sealed partial class Studio : ObservableObject, IDisposable
{
    private readonly DispatcherTimer _recoveryTimer;
    private Project? _recovered;
    private Task _recoveryWrite = Task.CompletedTask;
    private CancellationTokenSource? _build;
    private readonly Func<ISoundStream?> _sound;
    /// <summary>Listens to game controllers while a game is played.</summary>
    public Func<IPads?> OpenPads { get; }

    /// <param name="sound">Where previews and games are heard. The computer's own sound output unless a test gives another.</param>
    /// <param name="pads">Which game controllers to listen to. Those of this computer unless a test gives another.</param>
    public Studio(AppSettings settings, Func<ISoundStream?>? sound = null, IUpdates? updates = null, Func<IPads?>? pads = null)
    {
        OpenPads = pads ?? (() => new Pads(settings.Buttons));
        Settings = settings;
        _sound = sound ?? SoundOut.Open;
        Rooms = new RoomEditor(this);
        Art = new ArtEditor(this);
        Events = new EventEditor(this);
        Music = new MusicEditor(this, _sound);
        Screens = new ScreensEditor(this);
        Code = new CodeEditor(this);
        Updates = new UpdateModel(this, updates ?? new Updates());
        Lesson = new Lesson(this);
        Commands = CreateCommands();
        _recoveryTimer = new(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) => KeepRecoveryCopy());
        _recoveryTimer.Stop();
    }

    public AppSettings Settings { get; }
    public IShell Shell { get; set; } = null!;
    public RoomEditor Rooms { get; }
    public ArtEditor Art { get; }
    public EventEditor Events { get; }
    public MusicEditor Music { get; }
    public ScreensEditor Screens { get; }
    public CodeEditor Code { get; }
    public UpdateModel Updates { get; }
    public Lesson Lesson { get; }
    public ImmutableArray<Command> Commands { get; }

    public EditSession? Session { get; private set; }
    public string? Folder { get; private set; }
    public Project Project => Session?.Project ?? throw new InvalidOperationException("No project is open.");
    public bool IsOpen => Session is not null;
    public string ProjectName => Session?.Project.Settings.Name ?? "GGS";
    public string WindowTitle => Session is null ? "GGS" : $"{ProjectName}{(Session.IsChanged ? "*" : "")} - GGS";
    public string Context => Session is null ? "" : Section switch { Section.Rooms => Rooms.RoomName, Section.Sprites => Art.Id, Section.Events => Events.SheetName, Section.Music => Music.Name, Section.Screens => Screens.Title, Section.Code => Code.Title, _ => "Build" };
    public string SavedText => Session is null ? "" : Session.IsChanged ? "Not saved yet" : "Saved";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsRooms), nameof(IsSprites), nameof(IsEvents), nameof(IsMusic), nameof(IsScreens), nameof(IsCode), nameof(IsBuild), nameof(Context), nameof(ProblemsHere), nameof(HasProblemsHere), nameof(ProblemsHereText))]
    public partial Section Section { get; set; }
    public bool IsRooms { get => Section == Section.Rooms; set { if (value) Section = Section.Rooms; } }
    public bool IsSprites { get => Section == Section.Sprites; set { if (value) Section = Section.Sprites; } }
    public bool IsEvents { get => Section == Section.Events; set { if (value) Section = Section.Events; } }
    public bool IsMusic { get => Section == Section.Music; set { if (value) Section = Section.Music; } }
    public bool IsScreens { get => Section == Section.Screens; set { if (value) Section = Section.Screens; } }
    public bool IsCode { get => Section == Section.Code; set { if (value) Section = Section.Code; } }
    public bool IsBuild { get => Section == Section.Build; set { if (value) Section = Section.Build; } }

    /// <summary>The room map under the editor shows only its name. The workbench decides, by what was chosen for the section.</summary>
    [ObservableProperty] public partial bool MapFolded { get; set; }
    public string MapNote => Session is null ? "" : $"{Rooms.RoomName}, {(Project.Rooms.Count == 1 ? "1 room" : $"{Project.Rooms.Count} rooms")}";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(TargetName), nameof(TargetIndex))] public partial Target Target { get; set; }
    public string TargetName => HardwareProfile.For(Target).DisplayName;
    private Kept _targetNames;
    public IReadOnlyList<string> TargetNames => _targetNames.Of(Session is null ? [] : Project.Settings.Targets.Select(t => HardwareProfile.For(t).DisplayName));
    public int TargetIndex
    {
        get => Session is null ? -1 : Project.Settings.Targets.IndexOf(Target);
        set { if (Session is not null && value >= 0 && value < Project.Settings.Targets.Length) Target = Project.Settings.Targets[value]; }
    }

    // ---- Build state

    [ObservableProperty, NotifyPropertyChangedFor(nameof(StatusIcon), nameof(HasProblems), nameof(IsUntried), nameof(ProblemsHere), nameof(HasProblemsHere), nameof(ProblemsHereText))] public partial ImmutableArray<Diagnostic> Problems { get; set; } = [];
    [ObservableProperty] public partial string Status { get; set; } = "Not built yet";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(StatusIcon), nameof(StatusIsGood), nameof(StatusIsBad), nameof(ProblemsHere), nameof(HasProblemsHere), nameof(ProblemsHereText))] public partial bool? BuildWorked { get; set; }
    [ObservableProperty] public partial bool IsBuilding { get; set; }
    /// <summary>Says what the last export wrote and where.</summary>
    [ObservableProperty] public partial string Exported { get; private set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsUntried))] public partial string ReportText { get; set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsUntried))] public partial bool NeedsCompiler { get; set; }
    public bool HasProblems => !Problems.IsEmpty;
    public bool IsUntried => !HasProblems && !NeedsCompiler && ReportText.Length == 0;
    public bool StatusIsGood => BuildWorked == true;
    public bool StatusIsBad => BuildWorked == false;
    public string StatusIcon => BuildWorked switch { true => "Check", false => "Error", null => "Info" };

    /// <summary>Raised when anything in the project changed; carries the project as it was.</summary>
    public event Action<Project?>? ProjectChanged;

    public void Edit(string label, Func<Project, Project> edit, string? mergeKey = null) { if (!IsTelling) Session?.Apply(label, edit, mergeKey); }

    /// <summary>
    /// True while the window is being told that anything may have changed. A drop-down that is given a new list chooses
    /// for itself for a moment, and that must not be taken for the user's choice, so nothing can be edited meanwhile.
    /// </summary>
    internal bool IsTelling { get; private set; }
    internal void Tell(Action tell)
    {
        bool was = IsTelling;
        IsTelling = true;
        try { tell(); } finally { IsTelling = was; }
    }

    // ---- What the game takes up

    private BuildReport? _report;
    private Project? _reported;
    private Task _measuring = Task.CompletedTask;
    /// <summary>Empty while the project has a problem that stops it being measured.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasBudget), nameof(HasNoBudget))] public partial ImmutableArray<BudgetLine> Budget { get; private set; } = [];
    [ObservableProperty] public partial ImmutableArray<BudgetLine> ColourBudget { get; private set; } = [];
    /// <summary>Whether there is no budget because of a problem, and not because it is still being measured.</summary>
    [ObservableProperty] public partial bool CannotMeasure { get; private set; }
    public bool HasBudget => !Budget.IsEmpty;
    public bool HasNoBudget => Budget.IsEmpty;

    /// <summary>Measures in the background, one at a time, and again if the project changed meanwhile.</summary>
    private async void MeasureBudget()
    {
        if (!_measuring.IsCompleted || Session is null) return;
        while (Session is not null)
        {
            await (_measuring = Task.Delay(150)); // a brush stroke is many edits
            if (Session is null) return;
            var (project, target, report) = (Project, Target, _report?.Target == Target ? _report : null);
            bool current = ReferenceEquals(project, _reported);
            var work = Task.Run(() =>
            {
                ImmutableArray<Diagnostic> found = [.. Validator.Check(project)];
                try { return found.HasErrors() ? (found, [], []) : (found, Compiler.Budget.Measure(project, target, report, current), Compiler.Budget.Colours(project)); }
                catch (ProjectException) { return (found, ImmutableArray<BudgetLine>.Empty, ImmutableArray<BudgetLine>.Empty); }
            });
            _measuring = work;
            var (found, budget, colours) = await work;
            if (!found.SequenceEqual(Findings)) Findings = found;
            CannotMeasure = budget.IsEmpty;
            (Budget, ColourBudget) = (budget, colours);
            if (Session is null || ReferenceEquals(project, Project) && target == Target && (_report?.Target != Target || ReferenceEquals(report, _report))) return;
        }
    }

    // ---- Opening and saving

    /// <returns>Null when it opened, or what went wrong.</returns>
    public async Task<string?> OpenAsync(string folder)
    {
        folder = Path.GetFullPath(folder);
        if (!await MayLeaveAsync()) return null;
        var result = await Task.Run(() => ProjectStore.Load(folder));
        if (result.Project is null) return string.Join("\n", result.Diagnostics.Take(3));
        if (result.NeedsMigration)
        {
            string backup = await Task.Run(() => ProjectStore.BackUp(folder, DateTime.Now));
            Shell.Notify($"This project came from an older GGS. The original is kept in {Path.GetRelativePath(folder, backup)}.");
        }
        Attach(folder, new EditSession(result.Project));
        if (result.NeedsMigration) await SaveAsync();
        Problems = result.Diagnostics;
        if (await Task.Run(() => Recovery.Read(folder)) is { } recovered)
        {
            var answer = await Shell.AskAsync("Bring back unsaved work?", "GGS closed before the last changes were saved. You can undo this afterwards.", "Bring it back", "Discard it");
            if (answer == Answer.Yes) Edit("Bring back unsaved work", now => recovered with { Scripts = now.Scripts });
            else if (answer == Answer.No) Recovery.Clear(folder);
        }
        return null;
    }

    /// <summary>Copies a starter game, which is playable straight away, into a new folder.</summary>
    public async Task<string?> CreateAsync(string name, string parent, ImmutableArray<Target> targets, Starter? starter = null)
    {
        if (!await MayLeaveAsync()) return null;
        string folder = Path.Combine(parent, ProjectEdit.NewId(name, id => Directory.Exists(Path.Combine(parent, id)), "game"));
        var project = (starter ?? Starter.All[0]).Named(name, targets);
        try
        {
            await Task.Run(() =>
            {
                ProjectStore.Save(folder, project);
                File.WriteAllText(Path.Combine(folder, ".gitignore"), ProjectStore.WorkFolder + "/\n");
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return $"The project could not be made: {e.Message}"; }
        // MayLeaveAsync already asked, and the old project must not be asked about twice.
        Close();
        return await OpenAsync(folder);
    }

    /// <summary>Opens the lesson that was left unfinished, or makes a new game and starts one.</summary>
    public async Task<string?> StartLessonAsync(string parent)
    {
        if (Settings.Lessons.FirstOrDefault(l => l.Value < Lesson.Steps.Length && File.Exists(Path.Combine(l.Key, ProjectStore.ProjectFile))).Key is { } unfinished)
            return IsOpen && Folder == unfinished ? null : await OpenAsync(unfinished);
        var before = Session;
        if (await CreateAsync(Lesson.GameName, parent, [Target.GameGear, Target.MasterSystem], Starter.All.First(s => s.Id == Starter.Empty)) is { } error) return error;
        if (IsOpen && Session != before) Lesson.Begin();
        return null;
    }

    /// <summary>The finished games that come with the studio, by the names of their folders.</summary>
    public const string Fair = "clockwork-fair", Annex = "tidewick-annex";
    public static string ExampleFolder(string example) => Path.Combine(AppContext.BaseDirectory, "examples", example);
    /// <summary>Where new projects go unless the user chooses another place.</summary>
    public static string ProjectsFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) is { Length: > 0 } documents ? documents
        : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "GGS projects");

    /// <summary>Opens the user's own copy of a finished example game, making it the first time.</summary>
    public async Task<string?> OpenExampleAsync(string parent, string example)
    {
        string folder = Path.Combine(parent, example), original = ExampleFolder(example);
        if (!Directory.Exists(folder))
            try
            {
                // File by file, because saving a project leaves scripts to the user.
                await Task.Run(() =>
                {
                    if (!Directory.Exists(original)) throw new IOException("the example is missing. Reinstall GGS.");
                    foreach (string file in Directory.EnumerateFiles(original, "*", SearchOption.AllDirectories))
                    {
                        string to = Path.Combine(folder, Path.GetRelativePath(original, file));
                        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                        File.Copy(file, to);
                    }
                    File.WriteAllText(Path.Combine(folder, ".gitignore"), ProjectStore.WorkFolder + "/\n");
                });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return $"The example could not be copied: {e.Message}"; }
        return await OpenAsync(folder);
    }

    private async Task ShowExampleAsync(string example)
    {
        if (await OpenExampleAsync(ProjectsFolder, example) is { } error) Shell.Notify(error, isError: true);
    }

    private void Attach(string folder, EditSession session)
    {
        Close();
        (Folder, Session) = (folder, session);
        session.Changed += OnSessionChanged;
        session.GroupEnded += OnGroupEnded;
        Target = Project.Settings.Targets[0];
        Settings.Remember(folder);
        Rooms.Open(Project.Settings.Player.Room);
        Code.Load();
        Places.Clear();
        Section = Section.Rooms;
        RefreshAll(null);
        Lesson.Attach(folder);
    }

    private void Close()
    {
        _build?.Cancel();
        _recoveryTimer.Stop();
        Music.Stop();
        StopPoints.Clear();
        Copied = null;
        if (Session is not null) { Session.Changed -= OnSessionChanged; Session.GroupEnded -= OnGroupEnded; }
        (Folder, Session, _report, _reported, Budget, Findings) = (null, null, null, null, [], []);
        (Exported, CannotMeasure) = ("", false);
        (Problems, BuildWorked, Status, ReportText) = ([], null, "Not built yet", "");
        Speed.Clear();
    }

    private void OnSessionChanged(Project before)
    {
        if (BuildWorked is not null) (BuildWorked, Status) = (null, "Changed since the last build");
        Speed.Changed();
        if (!Project.Settings.Targets.Contains(Target)) Target = Project.Settings.Targets[0];
        _recoveryTimer.Stop();
        _recoveryTimer.Start();
        // While a stroke is being drawn only its picture is updated. The rest of the window follows when it ends.
        if (Session!.IsGrouping)
        {
            _behind ??= new(before);
            if (IsRooms) Rooms.Draw();
            else if (IsSprites) Art.Draw();
            else if (IsMusic) Music.Draw();
            return;
        }
        RefreshAll(before);
    }

    private sealed record Before(Project Project);
    private Before? _behind;
    private void OnGroupEnded()
    {
        if (_behind is { } b && IsOpen) RefreshAll(b.Project);
    }

    private void RefreshAll(Project? before)
    {
        _behind = null;
        Places.Touch();
        Rooms.RefreshAll();
        RefreshSection();
        MeasureBudget();
        ProjectChanged?.Invoke(before);
        Tell(() => OnPropertyChanged(string.Empty));
        RefreshCommands();
    }

    /// <summary>Only what is on screen follows each edit, so that painting stays quick.</summary>
    private void RefreshSection()
    {
        if (IsSprites) Art.Refresh();
        if (IsEvents) Events.Refresh();
        if (IsMusic) Music.Refresh();
        if (IsScreens) Screens.Refresh();
    }

    /// <summary>Tells the window that the room or section on screen changed.</summary>
    public void Touch()
    {
        Places.Touch();
        Tell(() => OnPropertyChanged(string.Empty));
        RefreshCommands();
    }

    public void RefreshCommands()
    {
        if (!Commands.IsDefault) foreach (var command in Commands) command.Refresh();
    }

    private void KeepRecoveryCopy()
    {
        if (!_recoveryWrite.IsCompleted) return; // still writing; the timer comes round again
        if (Settings.AutoSave && Session is { IsChanged: true, IsGrouping: var drawing } && !_autoSaving)
        {
            if (!drawing) _ = AutoSaveAsync(); // or else the timer comes round again
            return;
        }
        _recoveryTimer.Stop();
        if (Session is not { IsChanged: true } || ReferenceEquals(_recovered, Project)) return;
        var (folder, project) = (Folder!, Project);
        _recovered = project;
        _recoveryWrite = Task.Run(() =>
        {
            try { Recovery.Write(folder, project); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Save reports disk trouble; this copy is only a net
        });
    }

    private bool _autoSaving;
    /// <summary>Saves a moment after a change, if the preferences ask for it. After a failure it waits for the next change, and the recovery copy is kept meanwhile.</summary>
    private async Task AutoSaveAsync()
    {
        _autoSaving = true;
        try
        {
            _recoveryTimer.Stop();
            if (!await SaveAsync()) KeepRecoveryCopy();
        }
        finally { _autoSaving = false; }
    }

    public async Task<bool> SaveAsync()
    {
        if (Session is not { } session || Folder is not { } folder) return false;
        session.EndGroup();
        if (!await Code.WriteAsync()) return false;
        _recoveryTimer.Stop();
        await _recoveryWrite;
        var (project, previous) = (session.Project, session.LastSaved);
        try
        {
            await Task.Run(() => { ProjectStore.Save(folder, project, previous); Recovery.Clear(folder); });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Shell.Notify($"The project could not be saved: {e.Message}", isError: true);
            return false;
        }
        session.MarkSaved(project);
        if (session.IsChanged) _recoveryTimer.Start();
        Tell(() => OnPropertyChanged(string.Empty));
        RefreshCommands();
        return true;
    }

    /// <summary>Asks about unsaved work. False means stay.</summary>
    public async Task<bool> MayLeaveAsync()
    {
        if (Session is not { IsChanged: true }) return true;
        if (Settings.AutoSave && await SaveAsync()) return true;
        switch (await Shell.AskAsync("Save your changes?", $"{ProjectName} has changes that are not saved.", "Save", "Don't save"))
        {
            case Answer.Yes: return await SaveAsync();
            case Answer.No:
                _recoveryTimer.Stop();
                await _recoveryWrite;
                Recovery.Clear(Folder!);
                return true;
            default: return false;
        }
    }

    // ---- Building and playing

    /// <summary>Builds without blocking the window. A newer build replaces one that is still running.</summary>
    /// <param name="for">The console to build for, if not the one chosen at the top of the window.</param>
    public async Task<BuildResult?> BuildAsync(Project? from = null, Target? @for = null)
    {
        if (Session is null || Folder is not { } folder) return null;
        if (!await Code.WriteAsync()) return null;
        _build?.Cancel();
        var mine = _build = new CancellationTokenSource();
        var edited = Project;
        var project = from ?? Project;
        // Scripts may have been changed in another program since the project was opened.
        try { project = project with { Scripts = await Task.Run(() => ProjectStore.ReadScripts(folder)) }; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Shell.Notify($"The scripts could not be read: {e.Message}", isError: true); return null; }
        (IsBuilding, BuildWorked, Status) = (true, null, "Building");
        RefreshCommands();
        try
        {
            var (tools, problem) = await Task.Run(() => Toolchain.LocateAsync(mine.Token), mine.Token);
            NeedsCompiler = tools is null;
            if (tools is null)
            {
                Fail([problem!]);
                return null;
            }
            var progress = new Progress<string>(text => { if (_build == mine && IsBuilding) Status = text; });
            var target = @for ?? Target;
            var result = await Task.Run(() => new GameBuilder(tools).BuildAsync(project, target, Path.Combine(folder, ProjectStore.WorkFolder), progress, mine.Token), mine.Token);
            if (!result.Succeeded)
            {
                Fail(result.Diagnostics);
                return result;
            }
            Problems = result.Diagnostics;
            ReportText = result.Report!.ToText();
            (_report, _reported) = (result.Report, edited);
            MeasureBudget();
            bool current = ReferenceEquals(edited, Session?.Project);
            BuildWorked = current ? true : null;
            Status = current ? $"ROM ready, {result.Rom!.Length / 1024} KB" : "Changed since the last build";
            return result;
        }
        catch (OperationCanceledException) { return null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Fail([new(Severity.Error, "GGS299", $"The build stopped: {e.Message}")]);
            return null;
        }
        finally
        {
            if (_build == mine) (IsBuilding, _build) = (false, null);
            RefreshCommands();
        }

        void Fail(ImmutableArray<Diagnostic> problems)
        {
            (Problems, BuildWorked, ReportText) = (problems, false, "");
            int errors = problems.Count(p => p.Severity == Severity.Error);
            Status = errors == 1 ? "1 problem to fix" : $"{errors} problems to fix";
            Section = Section.Build;
        }
    }

    /// <summary>What was copied last in this project: tiles, an object, an area, an event or a rule. Another project has other tiles and kinds, so it does not go there.</summary>
    public object? Copied { get; private set; }

    /// <param name="words">What other programs get if it is pasted there.</param>
    public async Task CopyAsync(object thing, string words, string note, Offer? offer = null)
    {
        Copied = thing;
        await Shell.CopyWordsAsync(words);
        Events.CopiedChanged();
        RefreshCommands();
        Shell.Notify(note, offer: offer);
    }

    /// <summary>Raised when a game has started to run.</summary>
    public event Action? Played;

    public SpeedMeter Speed => field ??= new(this);
    public Places Places => field ??= new(this);
    /// <summary>Only the editor is left, without the panels round it. Not kept for the next start.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PanelsTip))] public partial bool PanelsHidden { get; set; }
    public string PanelsTip => $"{(PanelsHidden ? "Show the panels again" : "Hide all panels")} ({HidePanels.KeyText})";

    /// <summary>Where games stop to be looked at, kept from one play to the next.</summary>
    public HashSet<string> StopPoints { get; } = [];

    /// <param name="both">Runs the game on both consoles at once, side by side.</param>
    /// <param name="spot">Where in the room to start, in tiles, if not where the player would arrive.</param>
    public async Task PlayAsync(string? fromRoom = null, bool both = false, MapPosition? spot = null)
    {
        if (Session is null) return;
        Session.EndGroup();
        var project = Project;
        if (fromRoom is not null)
        {
            project = spot is { } s ? ProjectEdit.SetPlayerStart(project, fromRoom, s.X, s.Y) : ProjectEdit.StartIn(project, fromRoom);
            project = project with { Screens = project.Screens.Remove(ScreenKind.Title) }; // straight into the room
        }
        Music.Stop();
        var builds = new List<BuildResult>();
        // The console chosen at the top comes last, so that the report on screen is about that one.
        foreach (var target in both ? [.. Project.Settings.Targets.OrderBy(t => t == Target)] : new[] { Target })
        {
            if (await BuildAsync(project, target) is not { Succeeded: true } built) return;
            builds.Add(built);
        }
        string saves = Path.Combine(Folder!, ProjectStore.WorkFolder, "saves");
        var sessions = new List<PlaySession>();
        try
        {
            foreach (var build in builds.OrderBy(b => b.Target))
            {
                var emulator = await EmulatorSession.StartAsync(build.Rom!, build.Target);
                sessions.Add(new(emulator, build, project, _sound(), Path.Combine(saves, build.Target == Target.GameGear ? "gg.sav" : "sms.sav")));
            }
            Shell.ShowPlayWindow([.. sessions]);
            Played?.Invoke();
        }
        catch (EmulatorException e)
        {
            foreach (var session in sessions) await session.DisposeAsync();
            Shell.Notify(e.Message, isError: true);
        }
    }

    /// <summary>Builds every console's ROM and writes it, with its report and a list of things to check on a real console.</summary>
    public async Task ExportAsync()
    {
        if (Session is null) return;
        Session.EndGroup();
        var project = Project;
        var builds = new List<BuildResult>();
        foreach (var target in project.Settings.Targets.OrderBy(t => t == Target))
        {
            if (await BuildAsync(project, target) is not { Succeeded: true } built) return;
            builds.Add(built);
        }
        if (await Shell.PickFolderAsync("Choose where to put the game") is not { } folder) return;
        try
        {
            var files = await Task.Run(() => GameExport.Write(project, builds, folder));
            Exported = $"{string.Join(", ", files.Select(Path.GetFileName))} are in {folder}.";
            Section = Section.Build;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Shell.Notify($"The game could not be exported: {e.Message}", isError: true); }
    }

    public async Task InstallCompilerAsync()
    {
        IsBuilding = true;
        RefreshCommands();
        try
        {
            await Toolchain.InstallAsync(new Progress<string>(text => Status = text));
            NeedsCompiler = false;
            (Problems, Status) = ([], "The compiler is ready");
        }
        catch (Exception e) when (e is ProjectException or IOException or HttpRequestException or InvalidDataException or UnauthorizedAccessException or TaskCanceledException
            or InvalidOperationException or PlatformNotSupportedException or System.ComponentModel.Win32Exception) // the last one is "No" to Windows asking for permission
        {
            Status = "The compiler was not installed";
            Shell.Notify(e.Message, isError: true);
        }
        finally
        {
            IsBuilding = false;
            RefreshCommands();
        }
    }

    /// <summary>Opens whatever a problem is about.</summary>
    public void GoTo(Diagnostic problem)
    {
        if (problem.File is { } file && file.StartsWith("rooms/", StringComparison.Ordinal) && IsOpen)
        {
            string id = Path.GetFileNameWithoutExtension(file);
            if (Project.Rooms.ContainsKey(id)) Rooms.Open(id);
        }
        else if (problem.File is { } sprite && sprite.StartsWith("sprites/", StringComparison.Ordinal) && IsOpen && Project.Sprites.ContainsKey(Path.GetFileNameWithoutExtension(sprite))) { Section = Section.Sprites; Art.Open(Path.GetFileNameWithoutExtension(sprite), false); }
        else if (problem.File is { } tiles && tiles.StartsWith("tiles/", StringComparison.Ordinal) && IsOpen && Project.Tilesets.ContainsKey(Path.GetFileNameWithoutExtension(tiles))) { Section = Section.Sprites; Art.Open(Path.GetFileNameWithoutExtension(tiles), true); }
        else if (problem.File is { } events && events.StartsWith("events/", StringComparison.Ordinal) && IsOpen) Events.Open(Path.GetFileNameWithoutExtension(events));
        else if (problem.File is { } script && script.StartsWith("scripts/", StringComparison.Ordinal) && IsOpen) Code.Open(Path.GetFileNameWithoutExtension(script), problem.Line);
        else if (problem.File is { } tune && IsOpen && tune.StartsWith("music/", StringComparison.Ordinal) && Project.Songs.ContainsKey(Path.GetFileNameWithoutExtension(tune))) Music.Open(Path.GetFileNameWithoutExtension(tune), false);
        else if (problem.File is { } noise && IsOpen && noise.StartsWith("sounds/", StringComparison.Ordinal) && Project.Sounds.ContainsKey(Path.GetFileNameWithoutExtension(noise))) Music.Open(Path.GetFileNameWithoutExtension(noise), true);
        else if (IsOpen && Screens.IndexOf(problem) is >= 0 and var screen) Screens.Open(screen);
        else if (problem.File is { } kind && IsOpen && kind.StartsWith("objects/", StringComparison.Ordinal) && Project.Objects.ContainsKey(Path.GetFileNameWithoutExtension(kind))) Rooms.OpenKind(Path.GetFileNameWithoutExtension(kind));
        else if (problem.File == ProjectStore.ProjectFile && IsOpen)
        {
            Rooms.Open(Project.Settings.Player.Room);
            Rooms.Layer = Layer.Objects;
            Rooms.Chosen = ObjectChoice.Player;
        }
    }

    // ---- Commands

    private ImmutableArray<Command> CreateCommands()
    {
        bool Ready() => IsOpen;
        bool InRooms() => IsOpen && Section == Section.Rooms;
        var ctrl = KeyModifiers.Control;
        return
        [
            Play = new("Play", "Play", () => PlayAsync(), Ready, new(Key.F5)),
            PlayBoth = new("Play on both consoles", "Play", () => PlayAsync(both: true), () => IsOpen && Project.Settings.Targets.Length > 1, new(Key.F5, KeyModifiers.Shift)),
            Export = new("Export the game", "Export", ExportAsync, Ready, new(Key.E, ctrl)),
            PlayHere = new("Play from this room", "Flag", () => PlayAsync(Rooms.RoomId), Ready, new(Key.F6)),
            PlaySpot = new("Play from a spot you click", "Flag", () => { Rooms.ShowMap = false; Rooms.PickingSpot = !Rooms.PickingSpot; }, InRooms, new(Key.F6, KeyModifiers.Shift)),
            Build = new("Build ROM", "Build", async () => { if (await BuildAsync() is { Succeeded: true }) Section = Section.Build; }, Ready, new(Key.B, ctrl)),
            Undo = new("Undo", "Undo", () => Session!.Undo(), () => Session?.CanUndo == true && Section != Section.Code, new(Key.Z, ctrl)),
            Redo = new("Redo", "Redo", () => Session!.Redo(), () => Session?.CanRedo == true && Section != Section.Code, new(Key.Y, ctrl)),
            History = new("Undo history", "Clock", () => PastAsked?.Invoke(), () => Session is { } s && (s.CanUndo || s.CanRedo) && Section != Section.Code),
            FindUses = new("Find where this is used", "Search", () => InHand is var (what, id) ? ShowUsesAsync(what, id) : Task.CompletedTask, () => InHand is not null, new(Key.F, ctrl | KeyModifiers.Shift)),
            Back = new("Back to what was open before", "ArrowLeft", () => Places.GoBack(), () => Places.CanGoBack, new(Key.Left, KeyModifiers.Alt)),
            Forward = new("Forward again", "ArrowRight", () => Places.GoForward(), () => Places.CanGoForward, new(Key.Right, KeyModifiers.Alt)),
            Save = new("Save", "Save", async () => { await SaveAsync(); }, () => Session?.IsChanged == true, new(Key.S, ctrl)),
            New = new("New project", "Plus", () => Shell.ShowDialogAsync(new NewProjectDialog(this)), null, new(Key.N, ctrl)),
            Open = new("Open project", "Folder", async () =>
            {
                if (await Shell.PickFolderAsync("Open a GGS project folder") is { } folder && await OpenAsync(folder) is { } error) Shell.Notify(error, isError: true);
            }, null, new(Key.O, ctrl)),
            StartLesson = new("Your first game, step by step", "Flag", async () => { if (await StartLessonAsync(ProjectsFolder) is { } error) Shell.Notify(error, isError: true); }),
            OpenFair = new("Open the example game Clockwork Fair", "Play", () => ShowExampleAsync(Fair)),
            OpenAnnex = new("Open the example game Tidewick Annex", "Play", () => ShowExampleAsync(Annex)),
            Port = new("Port a screenshot", "Image", () => Shell.ShowPortWindow(), Ready, new(Key.P, ctrl)),
            MeasureSpeed = new("Measure the speed of every room", "Clock", () => Speed.IsMeasuring ? Task.CompletedTask : Speed.MeasureAsync(), Ready),
            HidePanels = new("Hide or show all panels", "Larger", () => PanelsHidden = !PanelsHidden, Ready, new(Key.F11)),
            Shortcuts = new("Keyboard shortcuts", "Keyboard", () => Shell.ShowDialogAsync(new ShortcutsDialog(this)), null, new(Key.F1, KeyModifiers.Shift)),
            Guide = new("User guide", "Info", () => Shell.ShowGuide(), null, new(Key.F1)),
            Search = new("Search everything", "Search", () => Shell.ShowDialogAsync(new SearchDialog(this)), null, new(Key.K, ctrl)),
            Preferences = new("Preferences", "Settings", async () => { await Shell.ShowDialogAsync(new PreferencesDialog(this)); Settings.Save(); }, null, new(Key.OemComma, ctrl)),
            PlayButtons = new("Keys and controller", "Play", () => Shell.ShowDialogAsync(new ButtonsDialog(this))),
            CheckForUpdates = new("Check for updates", "Refresh", () => Updates.CheckAsync()),
            WhatsNew = new("What's new", "Star", () => Shell.ShowDialogAsync(new NewsDialog(this, [News.All[0]]))),
            VersionHistory = new("Version history", "Star", () => Shell.ShowDialogAsync(new HistoryDialog(this))),
            ProjectDetails = new("Project details", "Pencil", () => Shell.ShowDialogAsync(new ProjectDialog(this)), Ready),
            FullMap = new("Full map", "Map", () => { Section = Section.Rooms; Rooms.ShowMap = !Rooms.ShowMap; }, Ready, new(Key.M, ctrl)),
            new("Add a room", "Plus", Rooms.AddRoom, Ready),
            new("Copy this room", "Copy", Rooms.DuplicateRoom, Ready),
            new("Delete this room", "Delete", () => Rooms.DeleteRoomAsync(), () => IsOpen && Rooms.CanDeleteRoom),
            new("Import a reference image", "Image", () => Rooms.ImportReferenceAsync(), InRooms),
            new("Paste", "Copy", () => Section == Section.Events ? Events.PasteAsync() : Rooms.PasteAsync(), () => InRooms() || IsOpen && Section == Section.Events && Events.CanPaste, new(Key.V, ctrl)),
            new("Copy", "Copy", () => Section == Section.Events ? Events.CopySheetAsync() : Rooms.CopyAsync(), () => InRooms() && Rooms.CanCopy || IsOpen && Section == Section.Events && Events.HasSheet, new(Key.C, ctrl)),
            new("Keep the selected tiles as a group", "Layers", () => Rooms.KeepGroup(), () => InRooms() && Rooms.CanKeepGroup),
            new("Keep the selected tiles as a wall that joins itself", "Grid", () => Rooms.KeepGroup(joins: true), () => InRooms() && Rooms.CanKeepWall),
            new("Show or hide the reference image", "Eye", () => Rooms.ReferenceVisible = !Rooms.ReferenceVisible, () => InRooms() && Rooms.HasReference, new(Key.H, ctrl)),
            new("Show only icons in the section bar, or words too", "Layers", () => { Settings.SmallBar = !Settings.SmallBar; Settings.Save(); PreferencesDialog.ApplyLook(); }),
            new("Go to rooms", "Rooms", () => Section = Section.Rooms, Ready, new(Key.D1, ctrl)),
            new("Go to sprites and tiles", "Sprites", () => Section = Section.Sprites, Ready, new(Key.D2, ctrl)),
            new("Import a picture as tiles or a sprite", "Import", () => { Section = Section.Sprites; return Art.ImportAsync(); }, Ready),
            new("Go to events", "Events", () => Section = Section.Events, Ready, new(Key.D3, ctrl)),
            new("Go to music", "Music", () => Section = Section.Music, Ready, new(Key.D4, ctrl)),
            new("New music", "Plus", Music.NewSong, Ready),
            new("New sound", "Plus", () => Music.NewSound(), Ready),
            new("Import music or a sound", "Import", () => Music.ImportAsync(), Ready),
            new("Go to screens", "Image", () => Section = Section.Screens, Ready, new(Key.D5, ctrl)),
            new("Edit the title screen", "Image", () => Screens.Open(0), Ready),
            new("Edit the game over screen", "Image", () => Screens.Open(1), Ready),
            new("Edit the ending", "Image", () => Screens.Open(2), Ready),
            new("Add a chapter screen", "Image", () => { Section = Section.Screens; Screens.AddStory(); }, Ready),
            new("Edit health and counts on screen", "Image", () => Screens.Open(ScreensEditor.Play), Ready),
            new("Go to code", "Code", () => Section = Section.Code, Ready, new(Key.D6, ctrl)),
            new("Go to build", "Build", () => Section = Section.Build, Ready, new(Key.D7, ctrl)),
            new("New event", "Plus", () => Events.Add(Rooms.RoomId), Ready),
            new("New script", "Plus", () => Code.AddAsync(), Ready),
        ];
    }

    /// <summary>Tells, once, what changed since the version that last ran here. A new user has nothing to compare with.</summary>
    public async Task ShowNewsAsync()
    {
        string now = Updates.Number;
        string? last = Settings.LastVersion;
        if (last == now) return;
        Settings.LastVersion = now;
        Settings.Save();
        if (!Settings.IsFirstRun && News.Since(last) is { IsEmpty: false } news) await Shell.ShowDialogAsync(new NewsDialog(this, news));
    }

    public Command Play { get; private set; } = null!;
    public Command PlayBoth { get; private set; } = null!;
    public Command Export { get; private set; } = null!;
    public Command PlayHere { get; private set; } = null!;
    public Command PlaySpot { get; private set; } = null!;
    public Command Build { get; private set; } = null!;
    public Command Undo { get; private set; } = null!;
    public Command Redo { get; private set; } = null!;
    public Command History { get; private set; } = null!;
    public Command FindUses { get; private set; } = null!;
    public Command Back { get; private set; } = null!;
    public Command Forward { get; private set; } = null!;
    public Command Save { get; private set; } = null!;
    public Command New { get; private set; } = null!;
    public Command Open { get; private set; } = null!;
    public Command StartLesson { get; private set; } = null!;
    public Command OpenFair { get; private set; } = null!;
    public Command OpenAnnex { get; private set; } = null!;
    public Command Guide { get; private set; } = null!;
    public Command Shortcuts { get; private set; } = null!;
    public Command HidePanels { get; private set; } = null!;
    public Command MeasureSpeed { get; private set; } = null!;
    public Command Port { get; private set; } = null!;
    public Command Search { get; private set; } = null!;
    public Command Preferences { get; private set; } = null!;
    public Command PlayButtons { get; private set; } = null!;
    public Command CheckForUpdates { get; private set; } = null!;
    public Command WhatsNew { get; private set; } = null!;
    public Command VersionHistory { get; private set; } = null!;
    public Command ProjectDetails { get; private set; } = null!;
    public Command FullMap { get; private set; } = null!;

    partial void OnSectionChanged(Section oldValue, Section newValue)
    {
        Places.Touch();
        if (oldValue == Section.Code) _ = Code.WriteAsync();
        if (newValue == Section.Code) Code.Load();
        if (oldValue == Section.Music) Music.Stop();
        (Rooms.PickingSpot, Rooms.Pick) = (false, null);
        RefreshSection();
        RefreshCommands();
    }
    partial void OnTargetChanged(Target value)
    {
        if (BuildWorked is not null) (BuildWorked, Status) = (null, "Not built for this console yet");
        Rooms.RefreshAll();
        RefreshSection();
        MeasureBudget();
    }

    public void Dispose()
    {
        _recoveryTimer.Stop();
        _build?.Cancel();
        Music.Dispose();
    }
}
