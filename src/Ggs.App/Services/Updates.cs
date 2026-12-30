using System.Diagnostics;
using Velopack;
using Velopack.Exceptions;
using Velopack.Locators;
using Velopack.Sources;

namespace Ggs.App.Services;

/// <summary>What the studio needs from updating, so that tests can stand in for it.</summary>
public interface IUpdates
{
    /// <summary>False for a copy that was built from source, which cannot replace itself.</summary>
    bool IsInstalled { get; }
    /// <summary>The newer version, or null if this is the newest. Throws <see cref="UpdateException"/> with words for the user.</summary>
    Task<string?> CheckAsync();
    /// <summary>Fetches what the last check found.</summary>
    Task DownloadAsync(Action<int> progress, CancellationToken stop);
    /// <summary>Another copy of GGS is open. Installing now would stop it, and lose what is unsaved in it.</summary>
    bool OthersAreRunning { get; }
    /// <summary>Starts the installer, which waits for this program to close.</summary>
    void InstallWhenClosed(bool restart);
}

public sealed class UpdateException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Updates from the releases on GitHub, or from the folder or address in GGS_UPDATES.</summary>
public sealed class Updates : IUpdates
{
    public const string Home = "https://github.com/projectrelabel/GGS";
    private readonly UpdateManager? _manager;
    private UpdateInfo? _found;

    public Updates(string? from = null, IVelopackLocator? locator = null)
    {
        from ??= Environment.GetEnvironmentVariable("GGS_UPDATES");
        try { _manager = string.IsNullOrWhiteSpace(from) ? new(new GithubSource(Home, null, false), locator: locator) : new(from, locator: locator); }
        catch (Exception e) when (e is NotInstalledException or InvalidOperationException or PlatformNotSupportedException) { } // not an installed copy
    }

    public static string Version { get; } = typeof(Updates).Assembly.GetName().Version!.ToString(3);
    public bool IsInstalled => _manager is { IsInstalled: true };

    public async Task<string?> CheckAsync()
    {
        try
        {
            _found = await Installed().CheckForUpdatesAsync();
            return _found?.TargetFullRelease.Version.ToString();
        }
        catch (Exception e) when (e is not (UpdateException or OutOfMemoryException))
        {
            // Any failure here is a fault of the network, the releases page or the disk: updating must never stop the studio.
            throw new UpdateException(e is HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound }
                ? $"The releases page could not be found. If {Home} is private, GGS cannot read it." : $"GGS could not look for updates: {e.Message}", e);
        }
    }

    public async Task DownloadAsync(Action<int> progress, CancellationToken stop)
    {
        try { await Installed().DownloadUpdatesAsync(_found ?? throw new InvalidOperationException("Nothing was found to download."), progress, stop); }
        catch (Exception e) when (e is not (UpdateException or OperationCanceledException or OutOfMemoryException))
        {
            throw new UpdateException(e switch
            {
                ChecksumFailedException => "The update did not arrive whole, so it was not kept. Try again.",
                AcquireLockFailedException => "Another copy of GGS is already fetching the update.",
                _ => $"The update could not be downloaded: {e.Message}",
            }, e);
        }
    }

    public bool OthersAreRunning
    {
        get
        {
            var all = Process.GetProcessesByName("Ggs.App").Concat(Process.GetProcessesByName("ggs")).ToList();
            try { return all.Any(p => p.Id != Environment.ProcessId); }
            finally { all.ForEach(p => p.Dispose()); }
        }
    }

    public void InstallWhenClosed(bool restart)
    {
        try { Installed().WaitExitThenApplyUpdates(_found!.TargetFullRelease, silent: true, restart); }
        catch (Exception e) when (e is not (UpdateException or OutOfMemoryException)) { throw new UpdateException($"The update could not be installed: {e.Message}", e); }
    }

    private UpdateManager Installed() => IsInstalled ? _manager! : throw new UpdateException("This copy of GGS was not installed, so it cannot update itself.");

    /// <summary>Updates without a window, for the check that runs on every change: 0 is updated, 3 is already the newest.</summary>
    public static int Run()
    {
        try
        {
            var updates = new Updates();
            if (Task.Run(updates.CheckAsync).Result is null) return 3;
            Task.Run(() => updates.DownloadAsync(_ => { }, default)).Wait();
            updates.InstallWhenClosed(restart: false);
            return 0;
        }
        catch (AggregateException e)
        {
            try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "ggs-update.log"), e.ToString()); } catch (IOException) { }
            return 1;
        }
        catch (UpdateException) { return 1; }
    }
}
