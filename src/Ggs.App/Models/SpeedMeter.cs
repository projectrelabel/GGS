using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using Ggs.Core;
using Ggs.Emulation;

namespace Ggs.App.Models;

/// <summary>One room in the list of speeds.</summary>
public sealed record SpeedLine(string Id, string Name, int Most, string Text, bool IsSlow, bool IsClose)
{
    public bool IsFine => !IsSlow && !IsClose;
}

/// <summary>Measures how close each room is to slowing the game down.</summary>
public sealed partial class SpeedMeter(Studio studio) : ObservableObject
{
    private Project? _measured;
    private CancellationTokenSource? _stop;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasLines))] public partial ImmutableArray<SpeedLine> Lines { get; private set; } = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ButtonText))] public partial bool IsMeasuring { get; private set; }
    [ObservableProperty] public partial string Note { get; private set; } = "";
    /// <summary>The game has changed since.</summary>
    public bool IsOld => _measured is null;
    public bool HasLines => !Lines.IsEmpty;
    public string ButtonText => IsMeasuring ? "Stop" : HasLines ? "Measure again" : "Measure every room";

    public async Task MeasureAsync()
    {
        if (IsMeasuring) { _stop?.Cancel(); return; }
        if (studio.Session is null) return;
        studio.Session.EndGroup();
        // Without the title screen the game is in a room at once, and can be sent to any other.
        var edited = studio.Project;
        var project = edited with { Screens = edited.Screens.Remove(ScreenKind.Title) };
        var target = studio.Target;
        var stop = _stop = new();
        (IsMeasuring, Note) = (true, "Building the game");
        try
        {
            var built = await studio.BuildAsync(project, target);
            // Playing the game, for one, takes the place of this build.
            if (built is null) { if (_stop == stop) Note = "Stopped."; return; }
            if (!built.Succeeded) { Note = "The game has to build first."; return; }
            studio.Section = Section.Build;
            int count = project.Rooms.Count;
            var progress = new Progress<int>(done => { if (_stop == stop && IsMeasuring) Note = $"Playing room {Math.Min(done + 1, count)} of {count}"; });
            var found = await Task.Run(() => SpeedCheck.MeasureAsync(project, built.Rom!, target, built.Symbols, progress, stop.Token), stop.Token);
            if (_stop != stop) return;
            _measured = edited;
            Lines = [.. found.OrderByDescending(s => s.Late).ThenByDescending(s => s.Most).Select(s => new SpeedLine(s.Room, project.Rooms[s.Room].Name, s.IsSlow ? 100 : s.Most, Describe(s), s.IsSlow, s.IsClose))];
            string console = HardwareProfile.For(target).DisplayName;
            int slow = found.Count(s => s.IsSlow), close = found.Count(s => s.IsClose);
            Note = slow > 0 ? $"On {console}, {(slow == 1 ? "1 room slows" : $"{slow} rooms slow")} the game down. Fewer enemies near each other help the most." : close > 0 ? $"On {console} every room keeps up, but {(close == 1 ? "1 is" : $"{close} are")} nearly full." : $"On {console} every room keeps up.";
        }
        catch (OperationCanceledException) { if (_stop == stop) Note = "Stopped."; }
        catch (EmulatorException e) { Note = e.Message; }
        finally { if (_stop == stop) (IsMeasuring, _stop) = (false, null); }
    }

    private static string Describe(RoomSpeed s) => !s.IsKnown ? "Could not be measured, because the game leaves it at once" : s.IsSlow ? $"Slows down: {s.Late} of 100 frames come late" : $"{s.Most}% at its busiest, {s.Usual}% usually";

    /// <summary>What was measured may no longer be true.</summary>
    public void Changed()
    {
        if (_measured is null || ReferenceEquals(_measured, studio.Session?.Project) || IsMeasuring) return;
        _measured = null;
        Note = "The game has changed since this was measured.";
    }

    public void Clear()
    {
        _stop?.Cancel();
        (_stop, _measured, Lines, Note, IsMeasuring) = (null, null, [], "", false);
    }
}
