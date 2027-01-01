using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.App.Views;
using Ggs.Core;

namespace Ggs.App.Tests;

public class TalkTests
{
    private static T Named<T>(Desk desk, string name) where T : Control =>
        desk.Window.GetVisualDescendants().OfType<T>().First(c => c.IsEffectivelyVisible && AutomationProperties.GetName(c) == name);
    private static IEnumerable<T> All<T>(Desk desk) where T : Control => desk.Window.GetVisualDescendants().OfType<T>().Where(c => c.IsEffectivelyVisible);

    private static void ChooseFrom(Desk desk, Button button, string item)
    {
        var menu = (MenuFlyout)button.Flyout!;
        menu.Items.OfType<MenuItem>().First(i => (string)i.Header! == item).RaiseEvent(new(MenuItem.ClickEvent));
        desk.Settle();
    }

    [AvaloniaFact]
    public async Task Someone_asks_a_question_and_each_answer_does_something()
    {
        await using var desk = await Desk.OpenAsync(s => s.Scale = 100);
        var events = desk.Studio.Events;
        events.Add(desk.Rooms.RoomId);
        desk.Settle();

        // The words are said by someone new, who then gets a name and a picture.
        var who = Named<ComboBox>(desk, "Who");
        Assert.Equal(["nobody", "someone new"], who.Items.Cast<string>());
        who.SelectedIndex = 1;
        desk.Settle();
        var name = Named<TextBox>(desk, "Name of the person");
        desk.Click(name);
        name.SelectAll();
        desk.Type("Nan Tully");
        desk.Press(Avalonia.Input.Key.Enter);
        Assert.Equal("nan-tully", events.Sheet!.Rules[0].Then[0]["who"]);
        Named<ComboBox>(desk, "Picture of Nan Tully").SelectedIndex = 1;
        desk.Settle();
        Assert.NotNull(desk.Studio.Project.Speakers["nan-tully"].Sprite);

        ChooseFrom(desk, desk.Button("Add an action"), "Ask a question");
        Assert.Equal(["say", "ask", "if-answer", "if-answer"], events.Sheet!.Rules[0].Then.Select(p => p.Is));
        // One button for each answer, and one for the rule.
        var adders = All<Button>(desk).Where(b => b.Content as string == "Add an action").ToList();
        Assert.Equal(3, adders.Count);
        Assert.DoesNotContain("Ask a question", ((MenuFlyout)adders[0].Flyout!).Items.OfType<MenuItem>().Select(i => i.Header));
        ChooseFrom(desk, adders[0], "Restart the room");
        ChooseFrom(desk, All<Button>(desk).Where(b => b.Content as string == "Add an action").Last(), "Show words");
        Assert.Equal(["say", "ask", "if-answer", "restart-room", "if-answer", "after-answer", "say"], events.Sheet!.Rules[0].Then.Select(p => p.Is));

        var third = Named<TextBox>(desk, "Third");
        desk.Click(third);
        desk.Type("Maybe");
        Assert.Equal("Maybe", events.Sheet!.Rules[0].Then[1]["third"]);
        Assert.True(third.IsKeyboardFocusWithin);
        ChooseFrom(desk, All<Button>(desk).Where(b => b.Content as string == "Add an action").Last(), "If the answer is");
        Assert.Equal("3", events.Sheet!.Rules[0].Then[5]["answer"]);
        Assert.Contains("ask \"Are you sure?\" with the answers \"Yes\" and \"No\" and \"Maybe\".\nIf the answer is \"Yes\", restart the room.\nIf the answer is \"No\", nothing more happens.", events.Reading);
        Assert.Contains("say \"Hello.\" spoken by Nan Tully, then ask", events.Reading);
        Assert.Empty(events.Problems);
        Assert.NotNull(events.Talk);
        Assert.True(desk.Get<TalkPreview>().IsVisible);
        desk.Shot("talk-ask");

        // A question that goes takes its answers with it. A person who goes leaves the words.
        events.DeletePerson("nan-tully");
        Assert.Equal("", events.Sheet!.Rules[0].Then[0]["who"]);
        events.RemovePart(0, PartRole.Then, 1);
        Assert.Equal(["say", "restart-room", "say"], events.Sheet!.Rules[0].Then.Select(p => p.Is));
        desk.Studio.Undo.Execute(null);
        desk.Studio.Undo.Execute(null);
        desk.Settle();
        Assert.Equal("nan-tully", events.Sheet!.Rules[0].Then[0]["who"]);
        var built = await desk.Studio.BuildAsync();
        Assert.True(built?.Succeeded, string.Join("\n", desk.Studio.Problems));
    }

    [AvaloniaFact]
    public async Task The_picture_of_the_words_turns_its_pages()
    {
        await using var desk = await Desk.OpenAsync(s => { s.Theme = LookChoice.Light; s.Scale = 150; });
        desk.Studio.Edit("A person", p => p with { Speakers = p.Speakers.Add("nan", new("Nan Tully", p.Settings.Player.Sprite)) });
        var events = desk.Studio.Events;
        events.Add(desk.Rooms.RoomId);
        events.SetField(0, PartRole.Then, 0, "who", "nan");
        events.SetField(0, PartRole.Then, 0, "text", "You look cold, love. Have you walked all the way from the tide house?");
        desk.Settle();
        Assert.Equal((0, 3), (events.Talk!.Value.Page, events.Talk.Value.Pages));
        desk.Click(desk.Button("Next page"));
        Assert.Equal(1, events.Talk!.Value.Page);
        desk.Shot("talk-page");
    }

    [AvaloniaFact]
    public async Task Sections_stay_as_they_were_left()
    {
        await using var desk = await Desk.OpenAsync(s => s.Theme = LookChoice.Glass);
        desk.Studio.Section = Section.Screens;
        desk.Studio.Screens.Index = 0;
        if (!desk.Studio.Screens.HasScreen) desk.Studio.Screens.Add();
        desk.Settle();
        desk.Shot("folds-open");
        Fold Part(string header) => All<Fold>(desk).First(f => f.Header as string == header);
        var decoration = Part("Decoration");
        Assert.True(desk.Get<ComboBox>("FrameBox").IsEffectivelyVisible);
        desk.Click(decoration.GetVisualDescendants().OfType<Button>().First(b => b.Name == "PART_Head"));
        Assert.False(decoration.IsOpen);
        Assert.DoesNotContain(All<ComboBox>(desk), b => b.Name == "FrameBox");
        Assert.Contains("screen-decoration", desk.Studio.Settings.Folded);
        await desk.WaitAsync(() => desk.Studio.HasBudget, "the budget");
        desk.Click(Part("Hardware: all within limits").GetVisualDescendants().OfType<Button>().First(b => b.Name == "PART_Head"));
        desk.Shot("folds-shut");

        // Another section and back, and a window that opens later, find it the same.
        desk.Studio.Section = Models.Section.Rooms;
        desk.Settle();
        desk.Shot("folds-rooms");
        desk.Studio.Section = Models.Section.Screens;
        desk.Settle();
        Assert.False(Part("Decoration").IsOpen);
        var kept = desk.Studio.Settings.Folded;
        await using var later = await Desk.OpenAsync(s => s.Folded = kept);
        later.Studio.Section = Models.Section.Screens;
        later.Studio.Screens.Index = 0;
        if (!later.Studio.Screens.HasScreen) later.Studio.Screens.Add();
        later.Settle();
        Assert.False(All<Fold>(later).First(f => f.Header as string == "Decoration").IsOpen);
        later.Click(All<Fold>(later).First(f => f.Header as string == "Decoration").GetVisualDescendants().OfType<Button>().First(b => b.Name == "PART_Head"));
        Assert.DoesNotContain("screen-decoration", later.Studio.Settings.Folded);
    }

    [AvaloniaFact]
    public async Task Words_and_fades_have_their_choices()
    {
        await using var desk = await Desk.OpenAsync();
        desk.Studio.Section = Section.Screens;
        desk.Studio.Screens.Index = ScreensEditor.Play;
        desk.Settle();
        Named<ComboBox>(desk, "How fast words appear").SelectedIndex = 2;
        desk.Click(desk.Get<CheckBox>("FadesBox"));
        Assert.Equal((WordPace.Slow, false), (desk.Studio.Project.WordPace, desk.Studio.Project.Fades));
        desk.Shot("talk-play");
    }
}
