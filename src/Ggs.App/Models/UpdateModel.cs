using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ggs.App.Services;

namespace Ggs.App.Models;

/// <summary>
/// Looks for a newer GGS, fetches it, and installs it when the studio closes or the user chooses to restart.
/// Nothing is ever installed while the studio is open.
/// </summary>
public sealed partial class UpdateModel(Studio studio, IUpdates updates) : ObservableObject
{
    private readonly CancellationTokenSource _stop = new();
    private Task<bool>? _work;
    private bool _restart;

    public static string Version => $"Version {Updates.Version}";
    public string Number => Updates.Version;
    public bool IsInstalled => updates.IsInstalled;
    /// <summary>What happened last, for Preferences.</summary>
    [ObservableProperty] public partial string Text { get; private set; } = updates.IsInstalled ? "" : "This copy was not installed, so it cannot update itself.";
    [ObservableProperty] public partial bool IsBusy { get; private set; }
    [ObservableProperty] public partial int Percent { get; private set; }
    /// <summary>The version that is waiting to be installed.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsReady), nameof(ReadyText))] public partial string? Ready { get; private set; }
    public bool IsReady => Ready is not null;
    public string ReadyText => $"Restart to update to {Ready}";

    /// <summary>When the studio starts: says nothing unless there is something new.</summary>
    public async Task StartAsync()
    {
        if (updates.IsInstalled && studio.Settings.AutoUpdate) await FetchAsync();
    }

    /// <summary>When the user asks: always answers.</summary>
    [RelayCommand]
    public async Task CheckAsync()
    {
        if (!updates.IsInstalled) { studio.Shell.Notify(Text); return; }
        bool worked = await FetchAsync();
        if (Ready is null) studio.Shell.Notify(Text, isError: !worked);
        else if (await studio.Shell.AskAsync($"GGS {Ready} is ready", "Restart GGS now to use it. If you choose later, it is installed when you close GGS.", "Restart now", "Later") == Answer.Yes) Restart();
    }

    [RelayCommand]
    public void Restart()
    {
        if (Ready is null) return;
        if (updates.OthersAreRunning) { studio.Shell.Notify("GGS is open more than once, or is still building. Close the others first, so that nothing in them is lost.", isError: true); return; }
        _restart = true;
        studio.Shell.Close(); // asks about unsaved work on the way
    }

    /// <summary>The user chose to stay.</summary>
    public void CloseCancelled() => _restart = false;

    public void Closed()
    {
        _stop.Cancel();
        if (Ready is null || updates.OthersAreRunning) return; // the next start finds it again
        try { updates.InstallWhenClosed(_restart); }
        catch (UpdateException) { } // the window is gone, and this version still works
    }

    // A check that is already running is shared, so asking during the one at the start does not begin another.
    private Task<bool> FetchAsync() => _work is { IsCompleted: false } ? _work : _work = Work();

    private async Task<bool> Work()
    {
        if (Ready is not null) return true;
        (IsBusy, Percent, Text) = (true, 0, "Looking for updates");
        try
        {
            if (await Task.Run(updates.CheckAsync) is not { } version) { Text = $"GGS {Updates.Version} is the newest version."; return true; }
            Text = $"Downloading GGS {version}";
            var progress = new Progress<int>(p => Percent = p);
            await Task.Run(() => updates.DownloadAsync(((IProgress<int>)progress).Report, _stop.Token));
            (Ready, Text) = (version, $"GGS {version} is ready. It is installed when you close GGS.");
            return true;
        }
        catch (UpdateException e) { Text = e.Message; return false; }
        catch (OperationCanceledException) { return true; } // the studio is closing
        finally { IsBusy = false; }
    }
}
