using System.Collections.Immutable;
using Ggs.Compiler;
using Ggs.Core;
using Ggs.Core.Editing;
using Ggs.Emulation;

namespace Ggs.Tests;

/// <summary>The jumps that the editor shows are those of the game.</summary>
public class JumpTests
{
    private static Project Hills(WalkSpeed speed, JumpHeight height, (int X, int Y) at)
    {
        var project = Support.LoadSample("first-steps");
        string look = project.Objects.First(o => o.Value.Pushable).Value.Sprite;
        string[] rows =
        [
            .. Enumerable.Repeat(new string('.', 30), 6), "....####......................", "..............................", "..............................", "..........====................",
            "..................===.........", "..............................", "..............................", "......##.......####.....###...", "......##.......####...........", "..............................", "..............................", "..............................",
            "################...###########", "################...###########",
        ];
        return project with
        {
            Tilesets = project.Tilesets.SetItem("annex", project.Tilesets["annex"] with { Groups = [], Tiles = [new("air", false, [.. new byte[64]]), new("wall", true, [.. Enumerable.Repeat((byte)5, 64)]), new("ledge", false, [.. Enumerable.Repeat((byte)7, 64)]) { Ledge = true }] }),
            Objects = ImmutableSortedDictionary<string, ObjectKind>.Empty.Add("block", new("Block", look)),
            Rooms = project.Rooms.Clear().Add("hills", new Room { Name = "Hills", Tileset = "annex", Width = 30, Height = rows.Length, Side = true, Objects = [new("block-1", "block", 24, 16)],
                Tiles = [.. rows.SelectMany(r => r.Select(c => new Cell(c == '#' ? 1 : c == '=' ? 2 : 0)))] }),
            Events = project.Events.Clear(), Scripts = project.Scripts.Clear(), Variables = [], Jump = new() { Height = height },
            Settings = project.Settings with { Player = project.Settings.Player with { Room = "hills", X = at.X, Y = at.Y, Speed = speed } },
        };
    }

    [Theory]
    [InlineData(WalkSpeed.Normal, JumpHeight.Normal)]
    [InlineData(WalkSpeed.Normal, JumpHeight.High)]
    [InlineData(WalkSpeed.Fast, JumpHeight.Normal)]
    [InlineData(WalkSpeed.Fast, JumpHeight.Low)]
    public async Task Every_frame_of_a_jump_is_where_the_editor_says(WalkSpeed speed, JumpHeight height)
    {
        foreach (var at in new[] { (3, 16), (10, 16), (20, 16), (16, 11) })
        {
            var project = Hills(speed, height, at);
            var jumps = new Jumps(project, project.Rooms["hills"]);
            await using var game = await Game.StartAsync(project, Target.GameGear);
            byte[] here = await game.Emulator.KeepMomentAsync();
            foreach (var (way, keys) in new[] { (1, Keys.Right), (-1, Keys.Left), (0, Keys.None) })
                foreach (int holds in new[] { 4, 999 })
                {
                    await game.Emulator.ReturnToAsync(here);
                    var seen = new List<(int X, int Y)>();
                    // The press is seen one frame before the jump, and walking begins with that.
                    for (int i = 0; i < 150; i++)
                    {
                        await game.Emulator.HoldAsync((i == 0 ? Keys.None : keys) | (i < holds + 1 ? Keys.One : Keys.None));
                        await game.Emulator.RunAsync(1);
                        var s = await game.StateAsync();
                        if (seen.Count == 0 || i > 0) seen.Add((s.X, s.Y));
                    }
                    var said = jumps.Fly((at.Item1 * 8, at.Item2 * 8), way, 999, holds).Places.ToList();
                    int first = seen.FindIndex(p => p.Y != at.Item2 * 8), said1 = said.FindIndex(p => p.Y != at.Item2 * 8);
                    Assert.True(first > 0);
                    // From the first frame in the air, both are the same until the feet are on the ground again.
                    int shift = seen[first].X - said[said1].X;
                    Assert.InRange(Math.Abs(shift), 0, 2);
                    if (shift != 0) said = jumps.Fly((at.Item1 * 8 + shift, at.Item2 * 8), way, 999, holds).Places.ToList();
                    for (int i = said1; i < said.Count - 1; i++)
                        Assert.True(seen[first + i - said1] == said[i], $"{at} {way} held {holds}, frame {i}: the game has {seen[first + i - said1]}, the editor {said[i]}");
                }
        }
    }

    [Fact]
    public void It_says_where_the_player_can_land()
    {
        var project = Hills(WalkSpeed.Normal, JumpHeight.Normal, (3, 16));
        var jumps = new Jumps(project, project.Rooms["hills"]);
        Assert.Equal((20, 128), jumps.Stand(3, 10));      // pointing at the air above the floor means the floor below
        Assert.Equal((36, 128), jumps.Stand(5, 19));      // and pointing at the floor means on top of it
        Assert.Null(jumps.Stand(17, 15));                 // over a hole
        var near = jumps.From(13, 17)!;
        Assert.Equal(4, near.High);
        Assert.Equal((1, 4), (near.FarRight, near.FarLeft)); // the wall to the right is in the way of the head
        var room = project.Rooms["hills"];
        var open = new Jumps(project, room with { Tiles = [.. room.Tiles.Select((t, i) => i % room.Width is > 14 and < 19 && i / room.Width < 18 ? new Cell(0) : t)] }).From(15, 17)!;
        Assert.True(open.FarRight >= 4);                                  // over the hole
        Assert.Contains(open.Landings, l => l.Y == 128 && l.X >= 18 * 8);
        Assert.DoesNotContain(open.Landings, l => l.Y < 128 - 5 * 8);
        Assert.Null(new Jumps(project, project.Rooms["hills"] with { Side = false }).From(13, 17));
    }
}
