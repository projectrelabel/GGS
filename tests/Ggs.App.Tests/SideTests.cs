using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Ggs.App.Models;
using Ggs.App.Views;
using Ggs.Core;

namespace Ggs.App.Tests;

/// <summary>Rooms seen from the side: the choice, ledges, and how the player jumps.</summary>
public class SideTests
{
    private static bool Seen(Desk desk, string words) => desk.Window.GetVisualDescendants().OfType<Control>()
        .Any(c => c.IsEffectivelyVisible && (c is CheckBox { Content: string s } && s == words || c is TextBlock { Text: { } t } && t.StartsWith(words, StringComparison.Ordinal)));

    [AvaloniaFact]
    public async Task A_room_can_be_seen_from_the_side_and_back_again()
    {
        await using var desk = await Desk.OpenAsync();
        var studio = desk.Studio;
        Assert.Equal(0, studio.Rooms.ViewIndex);
        Assert.False(studio.Screens.CanJump);
        studio.Rooms.ViewIndex = 1; desk.Settle();
        Assert.True(studio.Rooms.Room.Side);
        Assert.Contains(desk.Window.GetVisualDescendants().OfType<Ggs.App.Controls.HelpMark>(), h => h.IsEffectivelyVisible && h.Text!.Contains("the player jumps and falls", StringComparison.Ordinal));
        desk.Shot("side-room");

        studio.Section = Section.Sprites; studio.Art.Open(studio.Rooms.Room.Tileset, true); desk.Settle(); desk.Settle();
        if (studio.Art.TileSolid) studio.Art.TileSolid = false;
        desk.Settle();
        Assert.True(Seen(desk, "Is a ledge"));
        studio.Art.TileLedge = true; desk.Settle();
        Assert.Contains(studio.Project.Tilesets[studio.Rooms.Room.Tileset].Tiles, t => t.Ledge);
        desk.Shot("side-ledge");
        studio.Art.TileSolid = true; desk.Settle();
        Assert.False(Seen(desk, "Is a ledge"));
        desk.Press(Key.Z, RawInputModifiers.Control); desk.Settle();

        studio.Section = Section.Rooms; desk.Settle();
        desk.Press(Key.Z, RawInputModifiers.Control); desk.Press(Key.Z, RawInputModifiers.Control); desk.Settle();
        Assert.Equal(0, studio.Rooms.ViewIndex);
    }

    [AvaloniaFact]
    public async Task The_jump_is_chosen_beside_the_attack()
    {
        await using var desk = await Desk.OpenAsync();
        var studio = desk.Studio;
        studio.Rooms.ViewIndex = 1;
        studio.Section = Section.Screens; desk.Settle(); desk.Settle();
        var screens = studio.Screens;
        desk.Press(Key.D5, RawInputModifiers.Control);
        screens.Index = 3; desk.Settle();
        Assert.True(screens.CanJump);
        (screens.JumpButton, screens.JumpHeight) = (1, 2);
        if (screens.AttackSounds.Count > 1) screens.JumpSound = 1;
        desk.Settle();
        Assert.Equal((2, JumpHeight.High), (studio.Project.Jump.Button, studio.Project.Jump.Height));
        screens.AttackIndex = 1; desk.Settle();
        screens.AttackButton = 1; desk.Settle();
        Assert.StartsWith("The attack is on the same button", screens.JumpNote);
        Assert.Contains(Validator.Check(studio.Project), p => p.Code == "GGS181");
        screens.JumpButton = 0; desk.Settle();
        Assert.StartsWith("A short press", screens.JumpNote);
        desk.Shot("side-jump");
    }
}
