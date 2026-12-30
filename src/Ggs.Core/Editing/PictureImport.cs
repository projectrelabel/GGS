using System.Collections.Immutable;

namespace Ggs.Core.Editing;

/// <param name="Rgba">Four bytes for each pixel, row by row.</param>
public sealed record SourcePicture(int Width, int Height, byte[] Rgba);

/// <summary>A picture reduced to one palette, ready to become tiles or frames.</summary>
public sealed record ReducedPicture(int Width, int Height, byte[] Indexes, Palette Palette, int ColoursBefore, int ColoursAfter)
{
    public uint[] Draw(Target target)
    {
        var colours = Picture.Colours(Palette, target);
        return [.. Indexes.Select(i => colours[i])];
    }
}

/// <summary>Turns any picture into sixteen colours the consoles can show.</summary>
public static class PictureImport
{
    private static readonly int[] Pattern = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];

    /// <param name="fixedPalette">Colours to match, or null to choose the best sixteen.</param>
    /// <param name="transparent">Entry 0 is see-through, so no solid pixel may use it.</param>
    /// <param name="mix">Mixes two colours in a fixed pattern where neither is close. A fixed pattern keeps repeated tiles the same.</param>
    /// <param name="cell">Both sides are made up to a multiple of this.</param>
    public static ReducedPicture Reduce(SourcePicture picture, int width, Palette? fixedPalette, bool transparent, bool mix, int cell)
    {
        width = Math.Clamp(width, 1, 1024);
        int height = Math.Clamp((int)Math.Round((double)picture.Height * width / picture.Width), 1, 1024);
        int w = (width + cell - 1) / cell * cell, h = (height + cell - 1) / cell * cell;
        var colours = new Rgb?[w * h];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int from = ((int)((y + 0.5) * picture.Height / height) * picture.Width + (int)((x + 0.5) * picture.Width / width)) * 4;
                if (picture.Rgba[from + 3] >= 128) colours[y * w + x] = new(picture.Rgba[from], picture.Rgba[from + 1], picture.Rgba[from + 2]);
            }
        var solid = colours.OfType<Rgb>().ToList();
        bool gaps = transparent || solid.Count < colours.Length;
        var palette = fixedPalette ?? Choose(solid, gaps);
        int first = transparent || gaps && fixedPalette is null ? 1 : 0;
        var indexes = new byte[w * h];
        var nearest = new Dictionary<Rgb, (byte Best, byte Next, int Share)>();
        for (int i = 0; i < indexes.Length; i++)
        {
            if (colours[i] is not { } c) continue;
            if (!nearest.TryGetValue(c, out var pick)) nearest[c] = pick = Match(c, palette.GameGear, first);
            indexes[i] = mix && Pattern[i / w % 4 * 4 + i % w % 4] < pick.Share ? pick.Next : pick.Best;
        }
        return new(w, h, indexes, palette, solid.Distinct().Count(), indexes.Distinct().Count());
    }

    /// <summary>The closest entry, the best one to mix with it, and how many of sixteen pixels should take that one (never over half).</summary>
    private static (byte, byte, int) Match(Rgb c, ImmutableArray<Rgb> palette, int first)
    {
        int best = Enumerable.Range(first, palette.Length - first).MinBy(i => Distance(c, palette[i]));
        var (a, next, share, error) = (palette[best], best, 0, (double)Distance(c, palette[best]));
        for (int i = first; i < palette.Length; i++)
        {
            var b = palette[i];
            // Colours far apart make a coarse pattern rather than a new colour.
            if (b == a || Distance(a, b) > 24_000) continue;
            for (int n = 1; n <= 8; n++)
            {
                byte Mid(byte p, byte q) => (byte)((p * (16 - n) + q * n) / 16);
                double e = Distance(c, new(Mid(a.R, b.R), Mid(a.G, b.G), Mid(a.B, b.B))) + Distance(a, b) * 0.02;
                if (e < error) (next, share, error) = (i, n, e);
            }
        }
        return ((byte)best, (byte)next, share);
    }

    /// <summary>Weighted for the eye, which sees green best.</summary>
    private static int Distance(Rgb a, Rgb b)
    {
        int r = a.R - b.R, g = a.G - b.G, l = a.B - b.B;
        return 2 * r * r + 4 * g * g + 3 * l * l;
    }

    /// <summary>The colours that lose least: split the widest group until there are enough, then settle each on its members.</summary>
    private static Palette Choose(List<Rgb> pixels, bool gaps)
    {
        int room = gaps ? 15 : 16;
        var hw = HardwareProfile.GameGear;
        var counts = pixels.GroupBy(hw.Nearest).ToDictionary(g => g.Key, g => g.Count());
        List<Rgb> chosen;
        if (counts.Count <= room) chosen = [.. counts.Keys];
        else
        {
            var groups = new List<List<Rgb>> { counts.Keys.ToList() };
            static int Spread(List<Rgb> g) => new[] { g.Max(c => c.R) - g.Min(c => c.R), g.Max(c => c.G) - g.Min(c => c.G), g.Max(c => c.B) - g.Min(c => c.B) }.Max();
            while (groups.Count < room)
            {
                var widest = groups.MaxBy(g => g.Count == 1 ? -1.0 : Spread(g) * Math.Sqrt(g.Sum(c => (double)counts[c])))!;
                Func<Rgb, int> along = Spread(widest) == widest.Max(c => c.G) - widest.Min(c => c.G) ? c => c.G : Spread(widest) == widest.Max(c => c.R) - widest.Min(c => c.R) ? c => c.R : c => c.B;
                var order = widest.OrderBy(along).ThenBy(c => c.ToString(), StringComparer.Ordinal).ToList();
                double half = order.Sum(c => (double)counts[c]) / 2, seen = 0;
                int cut = 0;
                while (cut < order.Count - 1 && seen < half) seen += counts[order[cut++]];
                cut = Math.Clamp(cut, 1, order.Count - 1);
                groups.Remove(widest);
                groups.Add(order[..cut]);
                groups.Add(order[cut..]);
            }
            Rgb Average(IEnumerable<Rgb> g)
            {
                double n = 0, r = 0, gr = 0, b = 0;
                foreach (var c in g) { int k = counts[c]; n += k; r += c.R * k; gr += c.G * k; b += c.B * k; }
                return hw.Nearest(new((byte)(r / n), (byte)(gr / n), (byte)(b / n)));
            }
            chosen = [.. groups.Select(Average).Distinct()];
            for (int round = 0; round < 4; round++) chosen = [.. counts.Keys.GroupBy(c => chosen.MinBy(p => Distance(c, p))).Select(Average).Distinct()];
        }
        chosen.Sort((a, b) => (a.R * 3 + a.G * 6 + a.B).CompareTo(b.R * 3 + b.G * 6 + b.B));
        var black = new Rgb(0, 0, 0);
        if (gaps) chosen.Insert(0, black);
        while (chosen.Count < HardwareProfile.ColoursPerPalette) chosen.Add(black);
        return new([.. chosen], [.. chosen.Select(HardwareProfile.MasterSystem.Nearest)]);
    }

    /// <summary>The tiles of a picture that a set does not have yet. A mirrored tile counts as one it has.</summary>
    public static (ImmutableArray<Tile> Added, int All) NewTiles(ReducedPicture picture, IEnumerable<Tile> existing)
    {
        var pool = new TilePool(matchFlips: true);
        foreach (var tile in existing) pool.Add(tile.Pixels);
        int before = pool.Tiles.Count;
        var slices = TileConverter.Slice(picture.Indexes, picture.Width, 8, 8);
        foreach (var tile in slices) pool.Add(tile);
        return ([.. pool.Tiles.Skip(before).Select(t => new Tile(null, false, t))], slices.Length);
    }

    /// <summary>The frames of a sheet, without the empty ones.</summary>
    public static ImmutableArray<ImmutableArray<byte>> Frames(ReducedPicture picture) =>
        [.. TileConverter.Slice(picture.Indexes, picture.Width, 16, 16).Where(f => f.Any(v => v != 0))];
}
