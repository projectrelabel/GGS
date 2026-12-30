using System.Security.Cryptography;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.App.Views;
using Ggs.Core;
using Velopack.Locators;

namespace Ggs.App.Tests;

internal sealed class FakeUpdates : IUpdates
{
    public string? Newer { get; set; }
    public string? CheckFails { get; set; }
    public string? DownloadFails { get; set; }
    public int Checks { get; private set; }
    public List<bool> Installed { get; } = [];
    public bool IsInstalled { get; init; } = true;
    public bool OthersAreRunning { get; set; }
    public Task<string?> CheckAsync() { Checks++; return CheckFails is { } f ? Task.FromException<string?>(new UpdateException(f)) : Task.FromResult(Newer); }
    public Task DownloadAsync(Action<int> progress, CancellationToken stop) { progress(60); return DownloadFails is { } f ? Task.FromException(new UpdateException(f)) : Task.CompletedTask; }
    public void InstallWhenClosed(bool restart) => Installed.Add(restart);
}

public class UpdateTests
{
    [AvaloniaFact]
    public async Task An_update_is_fetched_at_the_start_and_installed_when_the_studio_closes()
    {
        var fake = new FakeUpdates { Newer = "9.8.7" };
        await using var desk = await Desk.OpenAsync(updates: fake);
        await desk.Studio.SaveAsync();
        await desk.Studio.Updates.StartAsync();
        desk.Settle();
        Assert.Equal("Restart to update to 9.8.7", desk.Studio.Updates.ReadyText);
        Assert.True(desk.Get<Avalonia.Controls.Button>("UpdateButton").IsEffectivelyVisible);
        desk.Shot("update-ready");
        Assert.Empty(fake.Installed); // nothing while the studio is open
        desk.Window.Close();
        await desk.WaitAsync(() => fake.Installed.Count > 0, "the installer");
        Assert.Equal([false], fake.Installed);
    }

    [AvaloniaFact]
    public async Task Restarting_asks_about_unsaved_work_first()
    {
        var fake = new FakeUpdates { Newer = "9.8.7" };
        await using var desk = await Desk.OpenAsync(updates: fake);
        await desk.Studio.Updates.StartAsync();
        desk.Rooms.AddRoom();
        Assert.True(desk.Studio.Session!.IsChanged);

        desk.Studio.Updates.Restart();
        await desk.WaitAsync(() => desk.Window.GetVisualDescendants().OfType<QuestionView>().Any(), "the question");
        ((QuestionDialog)desk.Get<QuestionView>().DataContext!).Close(); // stay
        await desk.WaitAsync(() => !desk.Window.GetVisualDescendants().OfType<QuestionView>().Any(), "the question to go");
        Assert.True(desk.Window.IsVisible);
        Assert.Empty(fake.Installed);

        fake.OthersAreRunning = true; // installing would stop them
        desk.Studio.Updates.Restart();
        desk.Settle();
        Assert.True(desk.Window.IsVisible);
        fake.OthersAreRunning = false;

        Assert.True(await desk.Studio.SaveAsync());
        desk.Studio.Updates.Restart();
        await desk.WaitAsync(() => fake.Installed.Count > 0, "the installer");
        Assert.Equal([true], fake.Installed);
    }

    [AvaloniaFact]
    public async Task Checking_always_answers_and_trouble_never_stops_the_studio()
    {
        var fake = new FakeUpdates();
        await using var desk = await Desk.OpenAsync(s => s.AutoUpdate = false, updates: fake);
        var updates = desk.Studio.Updates;
        await updates.StartAsync();
        Assert.Equal(0, fake.Checks); // turned off
        await updates.CheckAsync();
        Assert.Contains("newest", updates.Text);
        fake.CheckFails = "No network.";
        await updates.CheckAsync();
        Assert.Equal("No network.", updates.Text);
        (fake.CheckFails, fake.Newer, fake.DownloadFails) = (null, "2.0.0", "Broken.");
        await updates.CheckAsync();
        Assert.Equal("Broken.", updates.Text);
        Assert.False(updates.IsReady);
        Assert.False(updates.IsBusy);
    }

    [AvaloniaFact]
    public void A_copy_built_from_source_says_that_it_cannot_update()
    {
        var updates = new Updates();
        Assert.False(updates.IsInstalled);
        Assert.Contains("not installed", new UpdateModel(new Studio(new()), updates).Text);
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task A_newer_release_is_found_and_fetched_whole(bool spoiled)
    {
        string root = Path.Combine(Path.GetTempPath(), "ggs-feed-" + Guid.NewGuid().ToString("n")), feed = Path.Combine(root, "feed"), packages = Path.Combine(root, "packages");
        Directory.CreateDirectory(feed);
        Directory.CreateDirectory(packages);
        try
        {
            var bytes = RandomNumberGenerator.GetBytes(50_000);
            const string file = "GgsStudio-0.9.0-full.nupkg";
            await File.WriteAllBytesAsync(Path.Combine(feed, file), bytes);
            string hash = Convert.ToHexString(SHA256.HashData(bytes)), old = Convert.ToHexString(SHA1.HashData(bytes));
            if (spoiled) (hash, old) = (new('0', 64), new('0', 40));
            await File.WriteAllTextAsync(Path.Combine(feed, "releases.win.json"),
                $$"""{"Assets":[{"PackageId":"GgsStudio","Version":"0.9.0","Type":"Full","FileName":"{{file}}","SHA1":"{{old}}","SHA256":"{{hash}}","Size":{{bytes.Length}}}]}""");

            Updates At(string version) => new(feed, new TestVelopackLocator("GgsStudio", version, packages, root, root, Path.Combine(root, "Update.exe"), "win"));
            Assert.Null(await At("0.9.0").CheckAsync());
            var updates = At("0.2.0");
            Assert.Equal("0.9.0", await updates.CheckAsync());
            var fetch = updates.DownloadAsync(_ => { }, default);
            if (spoiled) Assert.Contains("whole", (await Assert.ThrowsAsync<UpdateException>(() => fetch)).Message);
            else
            {
                await fetch;
                Assert.Equal(bytes, await File.ReadAllBytesAsync(Path.Combine(packages, file)));
            }
        }
        finally { Directory.Delete(root, true); }
    }
}
