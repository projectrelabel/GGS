using System.Collections.Immutable;
using Ggs.Core;

namespace Ggs.Compiler;

public enum BudgetLevel { Fine, Close, Over }

/// <param name="Advice">What to do about it, when it is close or over.</param>
public sealed record BudgetLine(string Name, int Used, int Limit, string Text, string? Advice = null)
{
    public BudgetLevel Level => Used > Limit ? BudgetLevel.Over : Used * 100 >= Limit * 85 ? BudgetLevel.Close : BudgetLevel.Fine;
    public double Share => Limit == 0 ? 0 : Math.Clamp((double)Used / Limit, 0, 1);
}

/// <summary>
/// What the game takes up. Everything drawn or placed is measured by the same conversion the build
/// uses, so it is exact while editing. Only the compiler knows the size of code and work RAM, so
/// those two come from the last build.
/// </summary>
public static class Budget
{
    public static ImmutableArray<BudgetLine> Measure(Project project, Target target, BuildReport? last = null, bool lastIsCurrent = false)
    {
        var data = GameData.Convert(project, target, measureOnly: true);
        var lines = ImmutableArray.CreateBuilder<BudgetLine>();
        void Add(string name, int used, int limit, string text, Func<string> advice)
        {
            var line = new BudgetLine(name, used, limit, text);
            lines.Add(line.Level == BudgetLevel.Fine ? line : line with { Advice = advice() });
        }

        Add("Background tiles", data.BackgroundTiles, HardwareProfile.BackgroundTiles, $"{data.BackgroundTiles} of {HardwareProfile.BackgroundTiles}", () => TileAdvice(project, data));
        Add("Sprite tiles", data.AllSpriteTiles, HardwareProfile.SpriteTiles, $"{data.AllSpriteTiles} of {HardwareProfile.SpriteTiles}", () =>
        {
            var used = GameData.KindsIn(project).Where(project.Objects.ContainsKey).Select(k => project.Objects[k].Sprite).Append(project.Settings.Player.Sprite).Distinct();
            var (id, frames) = used.Select(s => (s, project.Sprites[s].Animations.Values.SelectMany(a => a).Distinct().Count())).MaxBy(x => x.Item2);
            return $"\"{id}\" has the most frames, {frames}, and each takes 4 tiles. Take out some steps, or let two objects share one sprite.";
        });

        var (line, where) = project.Rooms.Values.Select(r => (Sprites: SpritesOnALine(project, r), Room: r)).MaxBy(x => x.Sprites);
        Add("Sprites on a line", line, HardwareProfile.SpritesPerLine, $"{line} of {HardwareProfile.SpritesPerLine}", () => line > HardwareProfile.SpritesPerLine
            ? $"In \"{where.Name}\", {line / 2} things{(OnScreen(project) > 0 ? ", with the counts on screen," : "")} could end up side by side, and only {HardwareProfile.SpritesPerLine / 2} can be drawn at once. The game would take turns, so they would flicker. Take out {(line - HardwareProfile.SpritesPerLine) / 2}, or keep them apart with walls and doors to other rooms."
            : $"\"{where.Name}\" is as full as it can be: one more thing in the same row would make them flicker.");
        var (sprites, fullest) = project.Rooms.Values.Select(r => (2 * (r.Objects.Length + 1) + GameData.HudTiles(project) / 2, r)).MaxBy(x => x.Item1);
        Add("Sprites in a room", sprites, HardwareProfile.Sprites, $"{sprites} of {HardwareProfile.Sprites}", () => $"\"{fullest.Name}\" has the most objects. Move some to another room.");

        int banks = data.Banks.Banks.Count, bytes = data.Banks.Banks.Sum(b => b.Blocks.Sum(x => x.Bytes.Length));
        int rom = 32;
        while (rom < 32 + banks * 16) rom *= 2;
        Add("ROM", 32 + banks * 16, HardwareProfile.MaxRom / 1024, $"{rom} KB", () => "Rooms take the most space. Smaller rooms, or fewer sets of tiles, make the most difference.");
        lines[^1] = lines[^1] with { Text = $"{rom} of {HardwareProfile.MaxRom / 1024} KB" };
        if (last is not null)
        {
            string stale = lastIsCurrent ? "" : ", last build";
            Add("Code", last.CodeUsed, last.CodeLimit, $"{last.CodeUsed * 100.0 / last.CodeLimit:0}%{stale}", () =>
                project.Events.Count == 0 ? "Shorten your scripts." : $"\"{project.Events.Values.MaxBy(e => e.Rules.Sum(r => 1 + r.If.Length + r.Then.Length))!.Name}\" is the longest event. Shorter words and fewer actions help most.");
            Add("Work RAM", last.RamUsed, HardwareProfile.UsableRam, $"{last.RamUsed * 100.0 / HardwareProfile.UsableRam:0}%{stale}", () => "Scripts with large arrays use the most.");
        }
        return lines.ToImmutable();
    }

    /// <summary>
    /// The most sprites that could share one line: everything that stays put in a row, everything
    /// that can move there, and the player. Each thing is two sprites wide.
    /// </summary>
    public static int SpritesOnALine(Project project, Room room)
    {
        var still = room.Objects.Where(o => !project.Objects[o.Kind].CanMove && !Moves(project, room, o)).ToList();
        int most = still.Count == 0 ? 0 : still.Max(a => still.Count(b => b.Y <= a.Y && b.Y + 2 > a.Y));
        return 2 * (most + room.Objects.Length - still.Count + 1) + OnScreen(project);
    }

    /// <summary>Sprites in the top rows of the picture for the counts on screen, while those are below 10.</summary>
    private static int OnScreen(Project project) => (Math.Min(project.Hud.Length, HudItem.Most) + 1) / 2 * 2;

    /// <summary>Events can put an object anywhere.</summary>
    private static bool Moves(Project project, Room room, PlacedObject o) =>
        project.Events.Values.Any(e => e.Room is { } id && project.Rooms.TryGetValue(id, out var r) && ReferenceEquals(r, room) && e.Rules.Any(x => x.Then.Any(p => p.Is == "move-object" && p["object"] == o.Name)));

    private static string TileAdvice(Project project, GameData data)
    {
        string set = data.TilesetBytes.MaxBy(t => t.Value).Key;
        var rooms = project.Rooms.Values.Where(r => r.Tileset == set).ToList();
        var (room, own) = rooms.Select(r => (r, r.Tiles.Select(t => t.Index).Distinct().Count(i => rooms.All(o => ReferenceEquals(o, r) || o.Tiles.All(t => t.Index != i))))).MaxBy(x => x.Item2);
        return rooms.Count == 1 ? $"\"{room.Name}\" uses every tile of \"{set}\". Use some of them twice, or mirror them."
            : $"{own} tiles of \"{set}\" are only used in \"{room.Name}\". Give that room its own set of tiles.";
    }

    /// <summary>Colours in use, for each palette the game loads.</summary>
    public static ImmutableArray<BudgetLine> Colours(Project project)
    {
        int Count(IEnumerable<ImmutableArray<byte>> pictures) => pictures.SelectMany(p => p).Distinct().Count();
        var lines = ImmutableArray.CreateBuilder<BudgetLine>();
        foreach (string id in project.Rooms.Values.Select(r => r.Tileset).Distinct().Order(StringComparer.Ordinal))
        {
            var used = project.Rooms.Values.Where(r => r.Tileset == id).SelectMany(r => r.Tiles).Select(t => t.Index).Distinct();
            int n = Count(used.Select(i => project.Tilesets[id].Tiles[i].Pixels));
            lines.Add(new($"Colours, {id}", n, 16, $"{n} of 16"));
        }
        int s = Count(GameData.KindsIn(project).Where(project.Objects.ContainsKey).Select(k => project.Objects[k].Sprite).Append(project.Settings.Player.Sprite).Distinct().SelectMany(i => project.Sprites[i].Frames).Select(f => f.RemoveAll(v => v == 0)));
        lines.Add(new("Colours, sprites", s, 15, $"{s} of 15"));
        return lines.ToImmutable();
    }
}
