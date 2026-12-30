using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Ggs.App.Models;
using Ggs.Core;

namespace Ggs.App.Tests;

public class DemoTests
{
    [AvaloniaTheory]
    [InlineData(Studio.Fair, "Clockwork Fair", "fair")]
    [InlineData(Studio.Annex, "Tidewick Annex", "demo")]
    public async Task An_example_opens_as_a_copy_that_can_be_changed(string example, string title, string shot)
    {
        await using var desk = await Desk.OpenAsync(project: false);
        string parent = Path.Combine(Path.GetTempPath(), "ggs-demo-" + Guid.NewGuid().ToString("n"));
        try
        {
            Assert.Null(await desk.Studio.OpenExampleAsync(parent, example));
            desk.Settle();
            Assert.Equal(title, desk.Studio.ProjectName);
            Assert.Empty(Validator.Check(desk.Studio.Project));
            foreach (string room in desk.Studio.Project.Rooms.Keys) { desk.Rooms.Open(room); desk.Shot(shot + "-" + room); }
            // The map counts in cards, not in pixels.
            var places = desk.Studio.Project.Rooms.Values.Select(r => r.Position!).ToList();
            Assert.Distinct(places);
            Assert.All(places, at => Assert.True(at is { X: >= 0 and < 5, Y: >= 0 and < 5 }, at.ToString()));
            desk.Press(Key.M, RawInputModifiers.Control);
            desk.Shot(shot + "-map");
            foreach (var (key, name) in new[] { (Key.D2, "sprites"), (Key.D3, "events"), (Key.D4, "music"), (Key.D5, "screens"), (Key.D6, "code") }) { desk.Press(key, RawInputModifiers.Control); desk.Shot(shot + "-" + name); }
            Assert.Empty(desk.Studio.Problems);
            Assert.False(desk.Studio.Save.CanExecute(), "Looking round must not change the project.");

            // The next time, the user's own copy opens.
            desk.Studio.Edit("Rename", p => p with { Settings = p.Settings with { Author = "Someone" } });
            Assert.True(await desk.Studio.SaveAsync());
            Assert.Null(await desk.Studio.OpenExampleAsync(parent, example));
            Assert.Equal("Someone", desk.Studio.Project.Settings.Author);
            Assert.True((await desk.Studio.BuildAsync())?.Succeeded, string.Join("\n", desk.Studio.Problems));
        }
        finally { Directory.Delete(parent, true); }
    }
}
