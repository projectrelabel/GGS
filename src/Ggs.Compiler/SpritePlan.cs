using System.Collections.Immutable;
using Ggs.Core;

namespace Ggs.Compiler;

/// <summary>
/// The pictures of the game's sprites, and where each room keeps those it needs. The console has room for
/// 192 tiles of sprites at once, and a room loads only its own. The player's pictures come first and never move.
/// </summary>
/// <param name="Always">How many of the pictures every room has.</param>
/// <param name="Slots">How many the fullest room has.</param>
/// <param name="InRoom">For each room, the picture in each place after those that are always there, or -1 where it needs none.</param>
public sealed record SpritePlan(ImmutableArray<byte[]> Pictures, ImmutableArray<int> Player, ImmutableArray<int> Weapon, int Always, int Slots, string Fullest, IReadOnlyDictionary<string, ImmutableArray<int>> InRoom)
{
    public const int TilesEach = 4, PicturesInSet = 32, MostPictures = 254;

    internal static SpritePlan For(ImmutableArray<byte[]> pictures, ImmutableArray<int> player, ImmutableArray<int> weapon, int always, IEnumerable<(string Room, IEnumerable<int> Pictures)> rooms)
    {
        var needs = rooms.Select(r => (r.Room, Pictures: r.Pictures.Distinct().Order().ToList())).ToList();
        var (fullest, most) = needs.Select(n => (n.Room, n.Pictures.Count)).MaxBy(n => n.Count);
        // A picture keeps its place from room to room where it can, so that going through a door loads little.
        var home = new Dictionary<int, int>();
        foreach (int picture in needs.SelectMany(n => n.Pictures).GroupBy(p => p).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => g.Key))
        {
            var taken = needs.Where(n => n.Pictures.Contains(picture)).SelectMany(n => n.Pictures).Where(home.ContainsKey).Select(p => home[p]).ToHashSet();
            if (Enumerable.Range(0, most).FirstOrDefault(i => !taken.Contains(i), -1) is >= 0 and var free) home[picture] = free;
        }
        var inRoom = needs.ToDictionary(n => n.Room, n =>
        {
            var places = Enumerable.Repeat(-1, most).ToArray();
            foreach (int p in n.Pictures.Where(home.ContainsKey)) places[home[p]] = p;
            foreach (int p in n.Pictures.Where(p => !home.ContainsKey(p))) places[Array.IndexOf(places, -1)] = p;
            return places[..(Array.FindLastIndex(places, p => p >= 0) + 1)].ToImmutableArray();
        });
        return new(pictures, player, weapon, always, always + most, fullest, inRoom);
    }
}
