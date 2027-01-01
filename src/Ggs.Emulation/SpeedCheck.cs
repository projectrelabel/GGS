using System.Collections.Immutable;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.Emulation;

/// <summary>How much of the time for each frame a room needs.</summary>
/// <param name="Most">At its busiest, in percent. At 100 the game begins to slow down.</param>
/// <param name="Usual">On average, in percent.</param>
/// <param name="Late">How many of every hundred frames came late, rounded up.</param>
public sealed record RoomSpeed(string Room, int Most, int Usual, int Late)
{
    /// <summary>False if the game never stayed in the room, such as where an event leads straight on.</summary>
    public bool IsKnown => Usual > 0;
    /// <summary>A frame that comes late now and then, such as when someone begins to talk, is nothing to see.</summary>
    public bool IsSlow => Late > 2;
    public bool IsClose => !IsSlow && Most >= 85;
}

/// <summary>Plays each room for a few seconds, without showing it, and looks at how long the game works on every frame.</summary>
public static class SpeedCheck
{
    /// <summary>Where things are in ggs_state_t in engine/ggs_engine.h.</summary>
    private const int Room = 1, Paused = 5, Ticks = 6, Screen = 7, Line = 10, StateLength = 11;
    private const int Lines = 262, FramesAtOneSpot = 240, LongestHitch = 3, Opening = 24;
    /// <summary>Put in place of the line, to see whether the engine writes it again. It stands for the very end of a frame.</summary>
    private const byte NotYet = 191;

    /// <summary>The engine notes the line that is being drawn when its work is done. It begins at line 192. The console's counter goes back by six after line 218.</summary>
    public static int Percent(byte counter) => (counter < 192 ? counter + Lines - 192 : counter > 0xDA ? counter + 6 - 192 : counter - 192) * 100 / Lines;

    /// <param name="project">The project that the ROM was made from. It should have no title screen, which would be in the way.</param>
    /// <param name="progress">Told how many rooms are done.</param>
    public static async Task<ImmutableArray<RoomSpeed>> MeasureAsync(Project project, byte[] rom, Target target, IReadOnlyDictionary<string, int> symbols, IProgress<int>? progress = null, CancellationToken cancel = default)
    {
        var found = new RoomSpeed[project.Rooms.Count];
        int next = -1, done = 0;
        // Each works through the rooms with an emulator of its own.
        await Task.WhenAll(Enumerable.Range(0, Math.Min(found.Length, Math.Clamp(Environment.ProcessorCount / 2, 1, 4))).Select(async _ =>
        {
            await using var emulator = await EmulatorSession.StartAsync(rom, target, cancel);
            await emulator.RunAsync(60, cancel);
            // The first room may open with something to read, and the game waits for that.
            await ReadOnAsync(150);
            byte[] begin = await emulator.KeepMomentAsync(cancel);
            while (Interlocked.Increment(ref next) is var i && i < found.Length)
            {
                found[i] = await MeasureRoomAsync(i);
                progress?.Report(Interlocked.Increment(ref done));
            }

            // Presses a button until the player can walk.
            async Task ReadOnAsync(int presses)
            {
                for (int i = 0, free = 0; i < presses && free < 3; i++)
                {
                    // While there is something to read, the game does not get to the end of its usual work.
                    await emulator.WriteRamAsync(symbols["_ggs_state"] + Line, NotYet, cancel);
                    await emulator.RunAsync(16, cancel);
                    byte[] state = await emulator.ReadRamAsync(symbols["_ggs_state"], StateLength, cancel);
                    free = state[0] != 0 && state[Paused] == 0 && state[Screen] == 0 && state[Line] != NotYet ? free + 1 : 0;
                    if (free == 0) await emulator.PressAsync(Keys.One, 4, cancel);
                }
            }

            async Task<RoomSpeed> MeasureRoomAsync(int index)
            {
                string id = project.Rooms.Keys.ElementAt(index);
                var seen = new List<int>();
                int frames = 0, late = 0, most = 0;
                foreach (var spot in Spots(project, id))
                    if (!await WalkAsync(spot, false)) await WalkAsync(spot, true); // the way back is often right beside the player
                return new(id, most == 0 && late > 0 ? 100 : most, seen.Count == 0 ? 0 : (int)Math.Round(seen.Average()), frames == 0 ? 0 : (late * 100 + frames - 1) / frames);

                // False if the player soon walked out of the room.
                async Task<bool> WalkAsync(MapPosition spot, bool back)
                {
                    await emulator.ReturnToAsync(begin, cancel);
                    foreach (var (name, value) in new[] { ("_ggs__next_room", index), ("_ggs__next_x", spot.X), ("_ggs__next_y", spot.Y), ("_ggs_leaving", 1) })
                        await emulator.WriteRamAsync(symbols[name], (byte)value, cancel);
                    await emulator.HoldAsync(Keys.None, cancel);
                    await emulator.RunAsync(20, cancel); // the room opens
                    await ReadOnAsync(20);
                    int ticks = -1, since = 0, opening = 0;
                    for (int f = 0; f < FramesAtOneSpot; f++)
                    {
                        if (f % 20 == 0 && project.Health is { } health)
                            await emulator.WriteRamAsync(symbols["_ggs_vars"] + project.Variables.ToList().FindIndex(v => v.Name == health), project.Variables.First(v => v.Name == health).Start, cancel);
                        await emulator.HoldAsync(Pattern(f, back), cancel);
                        await emulator.WriteRamAsync(symbols["_ggs_state"] + Line, NotYet, cancel);
                        await emulator.RunAsync(1, cancel);
                        byte[] state = await emulator.ReadRamAsync(symbols["_ggs_state"], StateLength, cancel);
                        if (state[Room] != index) return f > FramesAtOneSpot / 2;
                        if (state[Paused] != 0 || state[Screen] != 0) { ticks = -1; continue; }
                        since++;
                        if (state[Line] == NotYet) continue;
                        // Its clock goes on by one each time the game does its usual work. If it went on by more, there was something to read, or a wait.
                        bool usual = ticks >= 0 && (byte)(state[Ticks] - ticks) == 1 && since - 1 <= LongestHitch;
                        // After a longer stop a room may open again, and while its colours come up nobody sees whether a frame is late.
                        if (!usual) opening = Opening;
                        else if (opening > 0) opening -= since;
                        else
                        {
                            frames += since;
                            late += since - 1;
                            if (since == 1) most = Math.Max(most, Percent(state[Line]));
                            seen.Add(since == 1 ? Percent(state[Line]) : 100);
                        }
                        (ticks, since) = (state[Ticks], 0);
                    }
                    return true;
                }
            }
        }));
        return [.. found];
    }

    /// <summary>To and fro, with a press of both buttons now and then, as a person might who looks round.</summary>
    private static Keys Pattern(int frame, bool back) =>
        ((frame % 160 / 40 + (back ? 1 : 0)) % 4) switch { 0 => Keys.Right, 1 => Keys.Left, 2 => Keys.Right | (back ? Keys.Up : Keys.Down), _ => Keys.Left | (back ? Keys.Down : Keys.Up) }
        | (frame % 30 < 3 ? Keys.One : frame % 90 is >= 45 and < 48 ? Keys.Two : Keys.None);

    /// <summary>Where the player comes in, and in a long level a place for every screen of it.</summary>
    private static IReadOnlyList<MapPosition> Spots(Project project, string id)
    {
        var room = project.Rooms[id];
        var start = project.Settings.Player;
        var spots = new List<MapPosition>();
        if (start.Room == id) spots.Add(new(start.X, start.Y));
        spots.AddRange(project.Rooms.Values.SelectMany(r => r.Exits).Where(e => e.To == id).Select(e => new MapPosition(e.ToX, e.ToY)));
        spots.AddRange(project.Events.Values.SelectMany(e => e.Rules).SelectMany(r => r.Then).Where(p => p.Is == "go-to" && p["room"] == id).Select(p => new MapPosition(p.Number("x"), p.Number("y"))));
        spots = [.. spots.Distinct().Take(3)];
        if (room.IsLong)
        {
            var jumps = new Jumps(project, room);
            for (int x = 10; x < room.Width; x += 20)
                if (Enumerable.Range(0, 20).Select(i => jumps.Stand(Math.Min(x + i, room.Width - 1), 0)).FirstOrDefault(s => s is not null) is { } at) spots.Add(new((at.X + 4) / 8, at.Y / 8));
        }
        if (spots.Count == 0)
            spots.AddRange(RoomEdit.Cells(new(0, 0, room.Width - 1, room.Height - 1)).Where(c => ProjectEdit.CanStand(project, id, c.X, c.Y)).OrderBy(c => Math.Abs(c.X - room.Width / 2) + Math.Abs(c.Y - room.Height / 2)).Select(c => new MapPosition(c.X, c.Y)).Take(1));
        return spots;
    }
}
