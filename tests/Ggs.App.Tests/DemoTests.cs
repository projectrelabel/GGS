using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Ggs.App.Models;
using Ggs.Core;

namespace Ggs.App.Tests;

public class DemoTests
{
    [AvaloniaFact]
    public async Task The_example_opens_as_a_copy_that_can_be_changed()
    {
        await using var desk = await Desk.OpenAsync(project: false);
        string parent = Path.Combine(Path.GetTempPath(), "ggs-demo-" + Guid.NewGuid().ToString("n"));
        try
        {
            Assert.Null(await desk.Studio.OpenDemoAsync(parent));
            desk.Settle();
            Assert.Equal("Tidewick Annex", desk.Studio.ProjectName);
            Assert.Empty(Validator.Check(desk.Studio.Project));
            foreach (string room in desk.Studio.Project.Rooms.Keys) { desk.Rooms.Open(room); desk.Shot("demo-" + room); }
            desk.Press(Key.M, RawInputModifiers.Control);
            desk.Shot("demo-map");
            foreach (var (key, name) in new[] { (Key.D2, "sprites"), (Key.D3, "events"), (Key.D4, "music"), (Key.D5, "screens"), (Key.D6, "code") }) { desk.Press(key, RawInputModifiers.Control); desk.Shot("demo-" + name); }
            Assert.Empty(desk.Studio.Problems);
            Assert.False(desk.Studio.Save.CanExecute(), "Looking round must not change the project.");

            // The next time, the user's own copy opens.
            desk.Studio.Edit("Rename", p => p with { Settings = p.Settings with { Author = "Someone" } });
            Assert.True(await desk.Studio.SaveAsync());
            Assert.Null(await desk.Studio.OpenDemoAsync(parent));
            Assert.Equal("Someone", desk.Studio.Project.Settings.Author);
            Assert.True((await desk.Studio.BuildAsync())?.Succeeded, string.Join("\n", desk.Studio.Problems));
        }
        finally { Directory.Delete(parent, true); }
    }
}
