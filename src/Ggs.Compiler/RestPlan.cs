using System.Collections.Immutable;
using Ggs.Core;

namespace Ggs.Compiler;

/// <summary>
/// Things that can be pushed are drawn as part of the background while they rest, because the console draws only
/// eight sprites on a line. They keep the sprites' colours. Where their picture is see-through the floor shows,
/// in the nearest colours that the sprites have, so that only works on floors whose colours are near enough.
/// </summary>
/// <param name="Most">How many can rest in one room. Each takes four background tiles that the game has left.</param>
/// <param name="FirstTile">The first of those tiles.</param>
/// <param name="Near">For each colour of a tileset, the entry of the sprites' palette that looks the same, or null.</param>
public sealed record RestPlan(int Most, int FirstTile, IReadOnlyDictionary<string, ImmutableArray<int?>> Near)
{
    /// <summary>Two steps of each colour on Game Gear. More than that is seen as a corner of another colour.</summary>
    private const int MostDifferent = 12000;
    /// <summary>A kind that stays as it is until somebody pushes it, and has one picture.</summary>
    public static bool CanRest(Project project, ObjectKind kind) => kind is { Pushable: true, Acts: false } && Look(project, kind).Distinct().Count() == 1;
    private static ImmutableArray<Cell> Look(Project project, ObjectKind kind) => project.Sprites[kind.Sprite].Animations is var a && a.GetValueOrDefault("idle") is { IsDefaultOrEmpty: false } idle ? idle : a.Values.First();

    internal static RestPlan For(Project project, Target target, int freeTiles, int firstFree)
    {
        // A script that draws for itself may use the same tiles or change the same places.
        bool draws = project.Scripts.Values.Any(s => new[] { "SMS_load", "SMS_VRAM", "SMS_setTile", "SMS_setNext", "SMS_setAddr", "SMS_print" }.Any(w => s.Contains(w, StringComparison.Ordinal)));
        int wanted = project.Rooms.Values.Select(r => r.Objects.Count(o => project.Objects.TryGetValue(o.Kind, out var k) && CanRest(project, k))).DefaultIfEmpty(0).Max();
        int most = draws ? 0 : Math.Clamp(freeTiles / 4, 0, wanted);
        var near = project.Rooms.Values.Select(r => r.Tileset).Distinct().ToDictionary(id => id, id => NearColours(project, target, id));
        var plan = new RestPlan(most, firstFree - most * 4, near);
        // It takes some of the space for code, so only a game that would flicker without it has it.
        bool helps = most > 0 && project.Rooms.Values.Any(r => Budget.SpritesOnALine(project, r, target, tens: true, flying: true) is > HardwareProfile.SpritesPerLine and var before
            && Budget.SpritesOnALine(project, r, target, tens: true, flying: true, rests: plan) < before);
        return helps ? plan : plan with { Most = 0 };
    }

    private static ImmutableArray<int?> NearColours(Project project, Target target, string tileset)
    {
        var player = project.Settings.Player;
        var sprites = project.Palettes[project.Sprites[player.Sprite].Palette].For(target).SetItem(0, project.Palettes[project.Tilesets[project.Rooms[player.Room].Tileset].Palette].For(target)[0]);
        int Different(Rgb a, Rgb b) { int r = a.R - b.R, g = a.G - b.G, c = a.B - b.B; return r * r * 3 + g * g * 6 + c * c; }
        return [.. project.Palettes[project.Tilesets[tileset].Palette].For(target).Select(c =>
            Enumerable.Range(0, 16).MinBy(i => Different(c, sprites[i])) is var i && Different(c, sprites[i]) <= MostDifferent ? i : (int?)null)];
    }

    /// <summary>Whether everything of a kind is sure to rest wherever it can be in a room. Elsewhere it may still do so, but the game does not count on it.</summary>
    /// <param name="open">The tiles of the room that something may stand on.</param>
    public bool SureToRest(Project project, Room room, string kind, bool[] open)
    {
        if (Most == 0 || !project.Objects.TryGetValue(kind, out var k) || !CanRest(project, k) || !room.Front.IsDefaultOrEmpty) return false;
        if (room.Objects.Count(o => project.Objects.TryGetValue(o.Kind, out var x) && CanRest(project, x)) > Most) return false;
        if (!project.Sprites[k.Sprite].Frames[Look(project, k)[0].Index].Contains((byte)0)) return true;
        var tiles = project.Tilesets[room.Tileset].Tiles;
        var floor = room.Tiles.Where((_, i) => open[i]).Select(c => c.Index).ToHashSet();
        foreach (var part in project.Events.Values.Where(e => e.Room is not null && ReferenceEquals(project.Rooms.GetValueOrDefault(e.Room), room)).SelectMany(e => e.Rules).SelectMany(r => r.Then))
            if (part.Is == "script") return false;
            else if (part.Is == "set-tile" && ProjectStore.FindTile(project.Tilesets[room.Tileset], part["tile"]) is { } cell) floor.Add(cell.Index);
        var near = Near[room.Tileset];
        return floor.All(i => tiles[i].Frames <= 1 && tiles[i].Pixels.Distinct().All(c => near[c] is not null));
    }
}
