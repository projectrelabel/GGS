using System.Collections.Immutable;

namespace Ggs.Core.Editing;

/// <summary>How big the pixels of the original game are in a screenshot of it, and where the first one starts.</summary>
/// <param name="Sure">From 0 to 1: how well the edges in the picture agree with it. 0 if none was found.</param>
public sealed record PixelGrid(double StepX, double StartX, double StepY, double StartY, double Sure)
{
    public bool IsFound => Sure > 0;
}

/// <summary>How a screenshot is fitted to a console.</summary>
public enum PortSize { WholeGameGear, FillGameGear, WholeMasterSystem, Own }

/// <param name="Part">The part of the picture that holds the game.</param>
public sealed record PortSettings(Area Part)
{
    public PortSize Size { get; init; }
    /// <summary>The width of one of the game's pixels in the picture, or null to find it.</summary>
    public double? PixelSize { get; init; }
    /// <summary>Whether to take out light that falls off towards the edges, or null to decide from the picture.</summary>
    public bool? EvenLight { get; init; }
    /// <summary>From 2 to 16, or null to decide from the picture.</summary>
    public int? Colours { get; init; }
    public int MostTiles { get; init; } = 200;
    /// <summary>A set to match and add to, with its colours, or null for a set of its own.</summary>
    public ImmutableArray<Tile>? Existing { get; init; }
    public Palette? Palette { get; init; }
}

/// <summary>The game's own picture, one entry for each of its pixels.</summary>
public sealed record PixelPicture(int Width, int Height, byte[] Indexes, ImmutableArray<Rgb> Colours, PixelGrid Grid, bool EvenedLight, bool IsClean);

/// <param name="Cells">One for each tile of the result, as in a room.</param>
/// <param name="Tiles">The whole set, the existing tiles first.</param>
/// <param name="Different">How many tiles it takes to show it exactly, with those of the existing set that it can use.</param>
/// <param name="Changed">How many places show a tile that is only alike.</param>
public sealed record PortedPicture(int Width, int Height, ImmutableArray<Cell> Cells, ImmutableArray<Tile> Tiles, Palette Palette, int Different, int Changed, PixelPicture Original)
{
    public uint[] Draw(Target target)
    {
        var colours = Picture.Colours(Palette, target);
        var pixels = new uint[Width * Height * 64];
        for (int i = 0; i < Cells.Length; i++) Picture.DrawTile(Tiles[Cells[i].Index].Pixels.AsSpan(), Cells[i], colours, pixels, Width * 8, i % Width * 8, i / Width * 8);
        return pixels;
    }
}

/// <summary>
/// Turns a screenshot of a game into tiles and a room. A screenshot is seldom the game's own picture: it was made
/// larger, perhaps blurred by a video, and photographed under uneven light. So the first step is to find
/// the pixels that the artist drew, and only then to fit them to a console.
/// </summary>
public static class Porting
{
    private const double SmallestPixel = 1.5, LargestPixel = 24;

    public static PortedPicture Port(SourcePicture picture, PortSettings settings, CancellationToken cancel = default)
    {
        var own = Recover(picture, settings, cancel);
        cancel.ThrowIfCancellationRequested();
        var (indexes, w, h) = Fit(own, settings.Size);
        var palette = settings.Palette ?? PaletteFor(own);
        if (settings.Palette is { } fixedPalette)
        {
            var nearest = own.Colours.Select(c => (byte)Nearest(c, fixedPalette.GameGear, 0)).ToArray();
            indexes = [.. indexes.Select(i => nearest[i])];
        }
        return Merge(indexes, w, h, palette, settings.Existing ?? [], settings.MostTiles, own, cancel);
    }

    // ---- The game's own pixels

    public static PixelPicture Recover(SourcePicture picture, PortSettings settings, CancellationToken cancel = default)
    {
        var part = Inside(settings.Part, picture);
        var grid = settings.PixelSize is { } size ? GridOf(picture, part, size) : GridFor(picture, part, cancel);
        cancel.ThrowIfCancellationRequested();
        var (pixels, w, h) = Sample(picture, part, grid);
        var exact = Exact(pixels);
        bool even = settings.EvenLight ?? (exact is null && IsUneven(pixels, w, h));
        if (even) { EvenOut(pixels, w, h); exact = null; }
        cancel.ThrowIfCancellationRequested();
        var (indexes, colours) = exact is not null && exact.Count <= (settings.Colours ?? 16) ? Index(pixels, exact) : Choose(pixels, settings.Colours);
        return new(w, h, indexes, colours, grid, even, exact is not null);
    }

    /// <summary>A small part, such as one character, may have too few edges to be sure of. Then the rest of the picture helps.</summary>
    private static PixelGrid GridFor(SourcePicture picture, Area part, CancellationToken cancel)
    {
        var grid = FindGrid(picture, part, cancel);
        if (part.Width * part.Height * 4L > (long)picture.Width * picture.Height) return grid;
        var whole = FindGrid(picture, new(0, 0, picture.Width, picture.Height), cancel);
        if (!whole.IsFound || whole.StepX < 1.01) return grid;
        // The rest could be something else, such as the page around a small game. So the edges in the part must agree with it too.
        double agree = (Score(Edges(picture, part, true), whole.StepX).Sure + Score(Edges(picture, part, false), whole.StepY).Sure) / 2;
        return agree >= (grid.StepX > 1.01 ? Math.Max(0.35, grid.Sure * 0.7) : 0.35) ? whole : grid;
    }

    public static Area Inside(Area part, SourcePicture picture)
    {
        int x = Math.Clamp(part.X, 0, picture.Width - 1), y = Math.Clamp(part.Y, 0, picture.Height - 1);
        return new(x, y, Math.Clamp(part.X + part.Width - x, 1, picture.Width - x), Math.Clamp(part.Y + part.Height - y, 1, picture.Height - y));
    }

    /// <summary>The picture without plain bars at its edges.</summary>
    public static Area Trim(SourcePicture picture)
    {
        bool Plain(int x, int y, int dx, int dy, int count)
        {
            var first = At(picture, x, y);
            for (int i = 1; i < count; i++) if (Distance(first, At(picture, x + dx * i, y + dy * i)) > 1200) return false;
            return true;
        }
        int left = 0, top = 0, right = picture.Width, bottom = picture.Height;
        while (bottom - top > 16 && Plain(0, top, 1, 0, picture.Width)) top++;
        while (bottom - top > 16 && Plain(0, bottom - 1, 1, 0, picture.Width)) bottom--;
        while (right - left > 16 && Plain(left, top, 0, 1, bottom - top)) left++;
        while (right - left > 16 && Plain(right - 1, top, 0, 1, bottom - top)) right--;
        // Nearly nothing left means that the picture itself is plain.
        return right - left <= 16 || bottom - top <= 16 ? new(0, 0, picture.Width, picture.Height) : new(left, top, right - left, bottom - top);
    }

    private static Rgb At(SourcePicture p, int x, int y)
    {
        int i = (y * p.Width + x) * 4, a = p.Rgba[i + 3];
        return a == 255 ? new(p.Rgba[i], p.Rgba[i + 1], p.Rgba[i + 2]) : new((byte)(p.Rgba[i] * a / 255), (byte)(p.Rgba[i + 1] * a / 255), (byte)(p.Rgba[i + 2] * a / 255));
    }

    /// <summary>
    /// Edges between colours can only be where one of the game's pixels ends. For each possible size of pixel this asks how
    /// well the edges agree on one place within it, which works even if the picture is blurred or the size is not a whole number.
    /// </summary>
    public static PixelGrid FindGrid(SourcePicture picture, Area part, CancellationToken cancel = default)
    {
        // A picture with few colours was never blurred, so its edges must agree nearly perfectly. If not, it is already the right size.
        bool sharp = IsSharp(picture, part);
        var (across, down) = (Edges(picture, part, true), Edges(picture, part, false));
        var (x, y) = (Best(across, SmallestPixel, LargestPixel, cancel), Best(down, SmallestPixel, LargestPixel, cancel));
        if (sharp && Math.Max(x.Sure, y.Sure) < 0.8) return new(1, part.X, 1, part.Y, 1);
        if (x.Sure == 0 && y.Sure == 0) return None(part);
        // The two are nearly always alike, so the surer one helps to find the other.
        if (x.Sure >= y.Sure && Math.Abs(y.Step / x.Step - 1) > 0.03) y = Near(down, x, cancel);
        else if (y.Sure > x.Sure && Math.Abs(x.Step / y.Step - 1) > 0.03) x = Near(across, y, cancel);
        return new(x.Step, part.X + x.Start, y.Step, part.Y + y.Start, Math.Max(x.Sure, y.Sure));

        static (double, double, double) Near(float[] edges, (double Step, double Start, double Sure) other, CancellationToken cancel) =>
            Best(edges, Math.Max(1.2, other.Step * 0.75), other.Step * 1.3, cancel) is { Item3: > 0 } found ? found : (other.Step, Score(edges, other.Step).Start, 0);
    }

    private static bool IsSharp(SourcePicture picture, Area part)
    {
        var seen = new HashSet<Rgb>();
        for (int y = 0; y < part.Height; y++)
            for (int x = 0; x < part.Width; x++) if (seen.Add(At(picture, part.X + x, part.Y + y)) && seen.Count > 256) return false;
        return true;
    }

    private static PixelGrid GridOf(SourcePicture picture, Area part, double size)
    {
        size = Math.Clamp(size, 1, 64);
        if (size < 1.01) return new(1, part.X, 1, part.Y, 1);
        var (x, y) = (Score(Edges(picture, part, true), size), Score(Edges(picture, part, false), size));
        return new(size, part.X + x.Start, size, part.Y + y.Start, 1);
    }

    /// <summary>For a picture without a grid: small enough for a room.</summary>
    private static PixelGrid None(Area part)
    {
        double step = Math.Max(1, Math.Max(part.Width / 256.0, part.Height / 224.0));
        return new(step, part.X, step, part.Y, 0);
    }

    private const int Bins = 8;

    /// <summary>How much edge there is at each place, in eighths of a pixel, added up over all rows or columns.</summary>
    private static float[] Edges(SourcePicture picture, Area part, bool across)
    {
        var (length, lines) = across ? (part.Width, part.Height) : (part.Height, part.Width);
        var found = new float[(length + 1) * Bins];
        var light = new float[length];
        for (int line = 0; line < lines; line++)
        {
            for (int i = 0; i < length; i++)
            {
                var c = across ? At(picture, part.X + i, part.Y + line) : At(picture, part.X + line, part.Y + i);
                light[i] = c.R * 0.3f + c.G * 0.6f + c.B * 0.1f;
            }
            for (int i = 1; i < length - 2; i++)
            {
                float a = Math.Abs(light[i] - light[i - 1]), b = Math.Abs(light[i + 1] - light[i]), c = Math.Abs(light[i + 2] - light[i + 1]);
                if (b <= 10 || b <= a || b < c) continue;
                // The top of the curve through the three is where the edge was before the picture was blurred.
                float shift = (a - c) / (2 * (a - 2 * b + c));
                found[Math.Clamp((int)MathF.Round((i + 1 + shift) * Bins), 0, found.Length - 1)] += Math.Min(b, 60);
            }
        }
        return found;
    }

    private static (double Step, double Start, double Sure) Best(float[] edges, double least, double most, CancellationToken cancel)
    {
        double all = edges.Sum(), length = edges.Length / (double)Bins;
        if (all < 60 * 40 || length < least * 6) return (1, 0, 0);
        // Two or three long lines agree with nearly any size. It takes edges in many places.
        double places = all * all / edges.Chunk(Bins).Sum(c => Math.Pow(c.Sum(), 2));
        if (places < 6) return (1, 0, 0);
        most = Math.Min(most, length / 4);
        var tried = new List<(double Step, double Start, double Sure)>();
        for (double f = 1 / most; f <= 1 / least; f += 1 / (5 * length)) { tried.Add(Score(edges, 1 / f)); if (tried.Count % 256 == 0) cancel.ThrowIfCancellationRequested(); }
        double top = tried.Max(t => t.Sure);
        if (top < 0.42) return (1, 0, 0);
        // Half and a third of the size fit as well, so the largest of the best is the one.
        var best = tried.Where(t => t.Sure >= top * 0.85).MaxBy(t => t.Step);
        best = tried.Where(t => Math.Abs(t.Step / best.Step - 1) < 0.04).MaxBy(t => t.Sure);
        for (double by = best.Step * best.Step / (10 * length); by > best.Step * 1e-5; by /= 2)
            foreach (double step in new[] { best.Step - by, best.Step + by })
                if (Score(edges, step) is var s && s.Sure > best.Sure) best = s;
        return best;
    }

    /// <summary>How well edges agree on a size, and where its first whole pixel starts.</summary>
    private static (double Step, double Start, double Sure) Score(float[] edges, double step)
    {
        double turn = 2 * Math.PI / (step * Bins), cos = Math.Cos(turn), sin = Math.Sin(turn), c = 1, s = 0, x = 0, y = 0, all = 0;
        for (int i = 0; i < edges.Length; i++)
        {
            x += edges[i] * c; y += edges[i] * s; all += edges[i];
            (c, s) = (c * cos - s * sin, s * cos + c * sin);
        }
        if (all == 0) return (step, 0, 0);
        double start = Math.Atan2(y, x) / (2 * Math.PI) * step;
        if (start < -step * 0.001) start += step;
        return (step, Math.Max(0, start), Math.Sqrt(x * x + y * y) / all);
    }

    /// <summary>One colour for each of the game's pixels, from the middle of the place it covers, where blur does least.</summary>
    private static (float[] Pixels, int Width, int Height) Sample(SourcePicture picture, Area part, PixelGrid grid)
    {
        static List<(int From, float[] Share)> Places(double start, double step, int from, int to)
        {
            var list = new List<(int, float[])>();
            double margin = step < 1.01 ? 0 : 0.2 * step;
            while (start - step >= from - step) start -= step;
            for (int n = 0; ; n++)
            {
                double a = start + n * step + margin, b = start + (n + 1) * step - margin;
                if (a >= to - 0.001) return list;
                double left = Math.Max(a, from), right = Math.Min(b, to);
                if (right - left < (b - a) * 0.6) continue; // most of it is outside
                int first = (int)Math.Floor(left + 1e-6), last = Math.Max(first, (int)Math.Ceiling(right - 1e-6) - 1);
                var share = new float[last - first + 1];
                for (int i = 0; i < share.Length; i++) share[i] = (float)(Math.Max(0, Math.Min(right, first + i + 1) - Math.Max(left, first + i)) / (right - left));
                list.Add((first, share));
            }
        }
        var columns = Places(grid.StartX, grid.StepX, part.X, part.X + part.Width);
        var rows = Places(grid.StartY, grid.StepY, part.Y, part.Y + part.Height);
        if (columns.Count == 0) columns.Add((part.X, [1]));
        if (rows.Count == 0) rows.Add((part.Y, [1]));
        // A scan at full size could still have millions of pixels. No room can show more than a corner of that.
        if (columns.Count > 1024) columns = columns[..1024];
        if (rows.Count > 1024) rows = rows[..1024];
        var pixels = new float[columns.Count * rows.Count * 3];
        Parallel.For(0, rows.Count, y =>
        {
            var (top, tall) = rows[y];
            for (int x = 0; x < columns.Count; x++)
            {
                var (left, wide) = columns[x];
                float r = 0, g = 0, b = 0;
                for (int j = 0; j < tall.Length; j++)
                    for (int i = 0; i < wide.Length; i++)
                    {
                        var c = At(picture, left + i, top + j);
                        float share = tall[j] * wide[i];
                        r += c.R * share; g += c.G * share; b += c.B * share;
                    }
                int to = (y * columns.Count + x) * 3;
                (pixels[to], pixels[to + 1], pixels[to + 2]) = (r, g, b);
            }
        });
        return (pixels, columns.Count, rows.Count);
    }

    // ---- Light

    /// <summary>The brightness of the background as a smooth curve over the picture: a bulge, and a slope in any direction.</summary>
    private static (double[] Curve, double Share) Background(float[] pixels, int w, int h)
    {
        int step = Math.Max(1, (int)Math.Sqrt(w * h / 20_000.0));
        var points = new List<(double[] At, double Light)>();
        for (int y = 0; y < h; y += step)
            for (int x = 0; x < w; x += step) points.Add((Terms(x, y, w, h), Math.Log(Math.Max(1, Light(pixels, y * w + x)))));
        var curve = new double[6];
        curve[0] = points.Select(p => p.Light).Order().ElementAt(points.Count / 2);
        double Off(in (double[] At, double Light) p) { double v = p.Light; for (int i = 0; i < 6; i++) v -= p.At[i] * curve[i]; return v; }
        // Each round trusts only what is close to the last curve, so drawings on the background count for less and less.
        foreach (double near in new[] { 0.5, 0.4, 0.3, 0.24, 0.2, 0.16, 0.16, 0.16, 0.16 })
        {
            var sums = new double[6, 7];
            foreach (var p in points)
            {
                double off = Off(p) / near;
                if (Math.Abs(off) >= 1) continue;
                double weight = (1 - off * off) * (1 - off * off);
                for (int i = 0; i < 6; i++)
                {
                    for (int j = 0; j < 6; j++) sums[i, j] += weight * p.At[i] * p.At[j];
                    sums[i, 6] += weight * p.At[i] * p.Light;
                }
            }
            if (Solve(sums) is not { } next) break;
            curve = next;
        }
        return (curve, points.Count(p => Math.Abs(Off(p)) < 0.08) / (double)points.Count);
    }

    private static double[] Terms(int x, int y, int w, int h)
    {
        double u = 2.0 * x / w - 1, v = 2.0 * y / h - 1;
        return [1, u, v, u * u, u * v, v * v];
    }

    private static double[]? Solve(double[,] m)
    {
        int n = m.GetLength(0);
        for (int i = 0; i < n; i++) m[i, i] += 1e-6;
        for (int c = 0; c < n; c++)
        {
            int pivot = Enumerable.Range(c, n - c).MaxBy(r => Math.Abs(m[r, c]));
            if (Math.Abs(m[pivot, c]) < 1e-9) return null;
            for (int k = 0; k <= n; k++) (m[c, k], m[pivot, k]) = (m[pivot, k], m[c, k]);
            for (int r = 0; r < n; r++)
            {
                if (r == c) continue;
                double by = m[r, c] / m[c, c];
                for (int k = c; k <= n; k++) m[r, k] -= by * m[c, k];
            }
        }
        return [.. Enumerable.Range(0, n).Select(i => m[i, n] / m[i, i])];
    }

    private static double[] Gains(double[] curve, int w, int h)
    {
        var gains = new double[w * h];
        for (int i = 0; i < gains.Length; i++)
        {
            var at = Terms(i % w, i / w, w, h);
            for (int k = 0; k < 6; k++) gains[i] += at[k] * curve[k];
        }
        double middle = gains.Average();
        for (int i = 0; i < gains.Length; i++) gains[i] = Math.Exp(Math.Clamp(gains[i] - middle, -0.7, 0.7));
        return gains;
    }

    /// <summary>True for a photograph or video of a screen: most of it is one background, and that is not equally bright everywhere.</summary>
    private static bool IsUneven(float[] pixels, int w, int h)
    {
        if (w * h < 1024) return false;
        var (curve, share) = Background(pixels, w, h);
        if (share < 0.45) return false;
        var gains = Gains(curve, w, h);
        return gains.Max() / gains.Min() > 1.08;
    }

    private static void EvenOut(float[] pixels, int w, int h)
    {
        var gains = Gains(Background(pixels, w, h).Curve, w, h);
        for (int i = 0; i < pixels.Length; i++) pixels[i] = (float)Math.Min(255, pixels[i] / gains[i / 3]);
    }

    private static double Light(float[] p, int i) => p[i * 3] * 0.3 + p[i * 3 + 1] * 0.6 + p[i * 3 + 2] * 0.1;

    // ---- Colours

    private static Rgb Round(float[] p, int i) => new((byte)Math.Clamp(MathF.Round(p[i * 3]), 0, 255), (byte)Math.Clamp(MathF.Round(p[i * 3 + 1]), 0, 255), (byte)Math.Clamp(MathF.Round(p[i * 3 + 2]), 0, 255));

    /// <summary>The colours of a clean screenshot, or null if there are more than sixteen that matter. A few stray pixels do not count.</summary>
    private static List<Rgb>? Exact(float[] pixels)
    {
        var counts = new Dictionary<Rgb, int>();
        int all = pixels.Length / 3;
        for (int i = 0; i < all; i++)
        {
            var c = Round(pixels, i);
            counts[c] = counts.GetValueOrDefault(c) + 1;
            if (counts.Count > 4096) return null;
        }
        var order = counts.OrderByDescending(c => c.Value).ThenBy(c => c.Key.ToString(), StringComparer.Ordinal).ToList();
        return order.Count <= 16 || order.Take(16).Sum(c => c.Value) >= all * 0.998 ? [.. order.Take(16).Select(c => c.Key)] : null;
    }

    private static (byte[], ImmutableArray<Rgb>) Index(float[] pixels, List<Rgb> colours)
    {
        var known = new Dictionary<Rgb, byte>();
        var indexes = new byte[pixels.Length / 3];
        for (int i = 0; i < indexes.Length; i++)
        {
            var c = Round(pixels, i);
            if (!known.TryGetValue(c, out byte at)) known[c] = at = (byte)Nearest(c, colours, 0);
            indexes[i] = at;
        }
        return (indexes, [.. colours]);
    }

    /// <summary>The colours that lose least. Without a number it stops where one more colour would hardly help, which for a game drawn in four colours is four.</summary>
    private static (byte[], ImmutableArray<Rgb>) Choose(float[] pixels, int? number)
    {
        // Groups of nearly equal colours stand in for all the pixels.
        var groups = new Dictionary<int, (double R, double G, double B, int N)>();
        for (int i = 0; i < pixels.Length; i += 3)
        {
            int key = (int)pixels[i] >> 3 << 10 | (int)pixels[i + 1] >> 3 << 5 | (int)pixels[i + 2] >> 3;
            var g = groups.GetValueOrDefault(key);
            groups[key] = (g.R + pixels[i], g.G + pixels[i + 1], g.B + pixels[i + 2], g.N + 1);
        }
        var points = groups.OrderBy(g => g.Key).Select(g => (R: g.Value.R / g.Value.N, G: g.Value.G / g.Value.N, B: g.Value.B / g.Value.N, g.Value.N)).ToArray();
        var chosen = new List<(double R, double G, double B)> { Middle(points.MaxBy(p => p.N)) };
        static (double, double, double) Middle((double R, double G, double B, int N) p) => (p.R, p.G, p.B);
        static double Far((double R, double G, double B, int N) p, (double R, double G, double B) c) => (2 * (p.R - c.R) * (p.R - c.R) + 4 * (p.G - c.G) * (p.G - c.G) + 3 * (p.B - c.B) * (p.B - c.B)) / 9;
        double Settle(List<(double R, double G, double B)> c)
        {
            double error = 0;
            for (int round = 0; round < 24; round++)
            {
                var sums = new (double R, double G, double B, int N)[c.Count];
                double now = 0;
                foreach (var p in points)
                {
                    int best = 0; double least = double.MaxValue;
                    for (int i = 0; i < c.Count; i++) if (Far(p, c[i]) is var d && d < least) (best, least) = (i, d);
                    now += least * p.N;
                    ref var s = ref sums[best];
                    s = (s.R + p.R * p.N, s.G + p.G * p.N, s.B + p.B * p.N, s.N + p.N);
                }
                for (int i = 0; i < c.Count; i++) if (sums[i].N > 0) c[i] = (sums[i].R / sums[i].N, sums[i].G / sums[i].N, sums[i].B / sums[i].N);
                if (round > 0 && now > error * 0.9999) return now;
                error = now;
            }
            return error;
        }
        int most = Math.Min(Math.Clamp(number ?? 16, 1, 16), points.Length), all = pixels.Length / 3;
        double before = Settle(chosen) / all;
        while (chosen.Count < most)
        {
            // The next one could start beside any of those there are, where the most pixels are far from it. The best place wins.
            var (next, after) = points.GroupBy(p => Enumerable.Range(0, chosen.Count).MinBy(i => Far(p, chosen[i])))
                .Select(g => new List<(double R, double G, double B)>(chosen) { Middle(g.MaxBy(p => Far(p, chosen[g.Key]) * Math.Sqrt(p.N))) })
                .Select(c => (Colours: c, Error: Settle(c) / all)).MinBy(c => c.Error);
            if (number is null && (before < 4 || chosen.Count > 1 && before < 160 && after > before * 0.85)) break;
            (chosen, before) = (next, after);
        }
        List<Rgb> colours = [.. chosen.Select(c => new Rgb((byte)Math.Round(c.R), (byte)Math.Round(c.G), (byte)Math.Round(c.B))).OrderBy(Brightness)];
        return Index(pixels, colours);
    }

    private static int Brightness(Rgb c) => c.R * 3 + c.G * 6 + c.B;
    private static int Distance(Rgb a, Rgb b)
    {
        int r = a.R - b.R, g = a.G - b.G, l = a.B - b.B;
        return 2 * r * r + 4 * g * g + 3 * l * l;
    }
    private static int Nearest(Rgb c, IReadOnlyList<Rgb> among, int first)
    {
        int best = first;
        for (int i = first + 1; i < among.Count; i++) if (Distance(c, among[i]) < Distance(c, among[best])) best = i;
        return best;
    }

    /// <summary>The picture's colours in the order it numbers them, with the rest of the sixteen black.</summary>
    public static Palette PaletteFor(PixelPicture picture)
    {
        var counts = new int[16];
        foreach (byte i in picture.Indexes) counts[i]++;
        ImmutableArray<Rgb> For(HardwareProfile hw)
        {
            var colours = Apart(picture.Colours, counts, hw);
            while (colours.Count < HardwareProfile.ColoursPerPalette) colours.Add(new(0, 0, 0));
            return [.. colours];
        }
        return new(For(HardwareProfile.GameGear), For(HardwareProfile.MasterSystem));
    }

    /// <summary>
    /// The nearest colours that the console has, except that two that differ in the picture stay different, and the
    /// lighter one stays lighter. Master System has so few greens that the shades of a one-colour game would run together.
    /// </summary>
    private static List<Rgb> Apart(ImmutableArray<Rgb> colours, int[] counts, HardwareProfile hw)
    {
        int step = 255 / (hw.LevelsPerChannel - 1);
        var all = new List<Rgb>();
        for (int r = 0; r < 256; r += step) for (int g = 0; g < 256; g += step) for (int b = 0; b < 256; b += step) all.Add(new((byte)r, (byte)g, (byte)b));
        // A wrong tint is seen sooner than a wrong brightness. Game Gear always has something close, so it matters most on Master System.
        double tint = hw.LevelsPerChannel > 4 ? 2 : 6;
        double Unlike(Rgb a, Rgb b)
        {
            double la = Brightness(a) / 10.0, lb = Brightness(b) / 10.0, r = a.R - la - b.R + lb, g = a.G - la - b.G + lb, bl = a.B - la - b.B + lb;
            // A clear tint keeps its strongest part, and does not turn grey.
            int most = Math.Max(b.R, Math.Max(b.G, b.B)), least = Math.Min(b.R, Math.Min(b.G, b.B)), top = Math.Max(a.R, Math.Max(a.G, a.B));
            double lost = hw.LevelsPerChannel > 4 || most - least < 30 || top == 0 ? 0
                : (b.R == most && a.R < top || b.G == most && a.G < top || b.B == most && a.B < top ? 60_000 : 0) + (a.R == a.G && a.G == a.B ? 30_000 : 0);
            return lost + 9 * (la - lb) * (la - lb) + tint * (2 * r * r + 4 * g * g + 3 * bl * bl);
        }
        var near = colours.Select(c => all.OrderBy(a => Unlike(a, c)).Take(24).ToArray()).ToArray();
        var chosen = near.Select(n => n[0]).ToList();
        double total = counts.Sum();
        double Cost(int i, Rgb c)
        {
            double cost = Unlike(c, colours[i]) * (0.3 + Math.Sqrt(counts[i] / total));
            for (int j = 0; j < colours.Length; j++)
            {
                if (j == i || colours[i] == colours[j]) continue;
                double clash = Math.Min(30_000, 6_000 + Distance(colours[i], colours[j]) * 4) * (hw.LevelsPerChannel > 4 ? 1 : 2.5);
                if (chosen[j] == c) cost += clash;
                else if (Math.Sign(Brightness(c) - Brightness(chosen[j])) is not 0 and var now && now != Math.Sign(Brightness(colours[i]) - Brightness(colours[j]))) cost += clash;
            }
            return cost;
        }
        for (int round = 0; round < 8; round++)
        {
            bool changed = false;
            for (int i = 0; i < chosen.Count; i++)
                if (near[i].MinBy(c => Cost(i, c)) is var best && best != chosen[i] && Cost(i, best) < Cost(i, chosen[i])) (chosen[i], changed) = (best, true);
            if (!changed) break;
        }
        return chosen;
    }

    // ---- Size

    /// <summary>Fits the picture to a console, made up to whole tiles with its most common colour.</summary>
    private static (byte[] Indexes, int Width, int Height) Fit(PixelPicture picture, PortSize size)
    {
        var (w, h, indexes) = (picture.Width, picture.Height, picture.Indexes);
        var (viewWidth, viewHeight) = size switch
        {
            PortSize.WholeMasterSystem => (HardwareProfile.MasterSystem.ViewWidth, HardwareProfile.MasterSystem.ViewHeight),
            PortSize.Own => (HardwareProfile.MapColumns * 8, HardwareProfile.MapRows * 8),
            _ => (HardwareProfile.GameGear.ViewWidth, HardwareProfile.GameGear.ViewHeight),
        };
        double shrink = size switch
        {
            PortSize.Own => 1,
            PortSize.FillGameGear => Math.Max(1, Math.Min((double)w / viewWidth, (double)h / viewHeight)),
            _ => Math.Max(1, Math.Max((double)w / viewWidth, (double)h / viewHeight)),
        };
        if (shrink > 1.001)
        {
            var (nw, nh) = (Math.Max(1, (int)Math.Round(w / shrink)), Math.Max(1, (int)Math.Round(h / shrink)));
            (indexes, w, h) = (Shrink(indexes, w, h, nw, nh), nw, nh);
        }
        var (toWidth, toHeight) = size == PortSize.Own ? (Math.Min(viewWidth, (w + 7) / 8 * 8), Math.Min(viewHeight, (h + 7) / 8 * 8)) : (viewWidth, viewHeight);
        return (Place(indexes, w, h, toWidth, toHeight, Around(indexes, w, h)), toWidth, toHeight);
    }

    /// <summary>In the middle of a larger or smaller frame.</summary>
    private static byte[] Place(byte[] indexes, int w, int h, int toWidth, int toHeight, byte fill)
    {
        if ((w, h) == (toWidth, toHeight)) return indexes;
        var result = new byte[toWidth * toHeight];
        Array.Fill(result, fill);
        int left = (toWidth - w) / 2, top = (toHeight - h) / 2;
        for (int y = Math.Max(0, top); y < Math.Min(toHeight, top + h); y++)
            for (int x = Math.Max(0, left); x < Math.Min(toWidth, left + w); x++) result[y * toWidth + x] = indexes[(y - top) * w + x - left];
        return result;
    }

    /// <summary>The most common colour along the edges.</summary>
    private static byte Around(byte[] indexes, int w, int h)
    {
        var counts = new int[16];
        for (int x = 0; x < w; x++) { counts[indexes[x]]++; counts[indexes[(h - 1) * w + x]]++; }
        for (int y = 0; y < h; y++) { counts[indexes[y * w]]++; counts[indexes[y * w + w - 1]]++; }
        return (byte)Array.IndexOf(counts, counts.Max());
    }

    /// <summary>
    /// Each new pixel takes a colour that is there, never a mixture. Colours that the picture has little of count for more,
    /// or thin lines and small letters would vanish into the background.
    /// </summary>
    private static byte[] Shrink(byte[] indexes, int w, int h, int toWidth, int toHeight)
    {
        var counts = new double[16];
        foreach (byte i in indexes) counts[i]++;
        var weight = counts.Select(c => Math.Pow(c + 1, -0.35)).ToArray();
        double sx = (double)w / toWidth, sy = (double)h / toHeight;
        var result = new byte[toWidth * toHeight];
        var votes = new double[16];
        for (int y = 0; y < toHeight; y++)
            for (int x = 0; x < toWidth; x++)
            {
                Array.Clear(votes);
                double left = x * sx, right = left + sx, top = y * sy, bottom = top + sy;
                for (int j = (int)top; j < Math.Min(h, bottom); j++)
                    for (int i = (int)left; i < Math.Min(w, right); i++)
                        votes[indexes[j * w + i]] += (Math.Min(bottom, j + 1) - Math.Max(top, j)) * (Math.Min(right, i + 1) - Math.Max(left, i));
                int best = 0;
                for (int c = 0; c < 16; c++) { votes[c] *= weight[c]; if (votes[c] > votes[best]) best = c; }
                result[y * toWidth + x] = (byte)best;
            }
        return result;
    }

    // ---- Tiles

    /// <summary>Cuts the picture into tiles, and lets similar ones share until few enough are left. The ones that show least go first.</summary>
    private static PortedPicture Merge(byte[] indexes, int w, int h, Palette palette, ImmutableArray<Tile> existing, int most, PixelPicture own, CancellationToken cancel)
    {
        // Existing tiles keep their numbers even if two are the same, so the pool only holds what is different.
        var pool = new TilePool(matchFlips: true);
        var numbers = new List<int>();
        for (int i = 0; i < existing.Length; i++) { pool.Add(existing[i].Pixels); if (pool.Tiles.Count > numbers.Count) numbers.Add(i); }
        int kept = pool.Tiles.Count;
        ImmutableArray<Cell> cells = [.. TileConverter.Slice(indexes, w, 8, 8).Select(pool.Add)];
        int n = pool.Tiles.Count, left = existing.Length + n - kept, different = left;
        var become = new Cell?[n];
        if (left > Math.Max(most, 1) && n > 1)
        {
            var uses = new int[n];
            foreach (var cell in cells) uses[cell.Index]++;
            var (distance, turn) = Compare(pool.Tiles, palette, cancel);
            var alive = Enumerable.Repeat(true, n).ToArray();
            var best = new int[n];
            void Find(int i)
            {
                best[i] = -1;
                for (int j = 0; j < n; j++) if (j != i && alive[j] && (best[i] < 0 || distance[i * n + j] < distance[i * n + best[i]])) best[i] = j;
            }
            for (int i = kept; i < n; i++) Find(i);
            for (; left > Math.Max(most, 1); left--)
            {
                int go = -1;
                double least = double.MaxValue;
                for (int i = kept; i < n; i++)
                    if (alive[i] && best[i] >= 0 && (double)distance[i * n + best[i]] * uses[i] is var cost && cost < least) (go, least) = (i, cost);
                if (go < 0) break;
                int to = best[go], how = turn[go * n + to];
                become[go] = new(to, (how & 1) != 0, (how & 2) != 0);
                alive[go] = false;
                uses[to] += uses[go];
                for (int i = kept; i < n; i++) if (alive[i] && best[i] == go) Find(i);
            }
        }
        var tiles = existing.ToBuilder();
        var final = new int[n];
        for (int i = 0; i < n; i++)
            if (i < kept) final[i] = numbers[i];
            else if (become[i] is null) { final[i] = tiles.Count; tiles.Add(new(null, false, pool.Tiles[i])); }
        int changed = 0;
        var result = ImmutableArray.CreateBuilder<Cell>(cells.Length);
        foreach (var cell in cells)
        {
            var c = cell;
            if (become[c.Index] is not null) changed++;
            while (become[c.Index] is { } next) c = new(next.Index, c.FlipX ^ next.FlipX, c.FlipY ^ next.FlipY);
            result.Add(c with { Index = final[c.Index] });
        }
        return new(w / 8, h / 8, result.MoveToImmutable(), tiles.ToImmutable(), palette, different, changed, own);
    }

    /// <summary>How different each two tiles look, and how the second has to be turned: 1 for left to right, 2 for upside down. Counts both single pixels and the general impression.</summary>
    private static (float[] Distance, byte[] Turn) Compare(IReadOnlyList<ImmutableArray<byte>> tiles, Palette palette, CancellationToken cancel)
    {
        const int Size = 64 * 3 + 16 * 3;
        int n = tiles.Count;
        float[] Look(ImmutableArray<byte> tile)
        {
            var look = new float[Size];
            for (int i = 0; i < 64; i++)
            {
                var c = palette.GameGear[tile[i]];
                Span<float> rgb = [c.R * 1.41f, c.G * 2f, c.B * 1.73f];
                int block = 192 + (i / 16 * 4 + i % 8 / 2) * 3;
                for (int k = 0; k < 3; k++) { look[i * 3 + k] = rgb[k] * 0.6f; look[block + k] += rgb[k] * 0.4f; }
            }
            return look;
        }
        var looks = Enumerable.Range(0, 4).Select(t => tiles.Select(p => Look(TileConverter.Flip(p, 8, (t & 1) != 0, (t & 2) != 0))).ToArray()).ToArray();
        var distance = new float[n * n];
        var turn = new byte[n * n];
        Parallel.For(0, n, new() { CancellationToken = cancel }, i =>
        {
            for (int j = 0; j < n; j++)
            {
                float least = float.MaxValue;
                for (byte t = 0; t < 4; t++)
                {
                    float d = Apart(looks[0][i], looks[t][j]);
                    if (d < least) { least = d; turn[i * n + j] = t; }
                }
                distance[i * n + j] = least;
            }
        });
        return (distance, turn);

        static float Apart(float[] a, float[] b)
        {
            var sum = System.Numerics.Vector<float>.Zero;
            int i = 0, wide = System.Numerics.Vector<float>.Count;
            for (; i <= a.Length - wide; i += wide) { var d = new System.Numerics.Vector<float>(a, i) - new System.Numerics.Vector<float>(b, i); sum += d * d; }
            float total = System.Numerics.Vector.Sum(sum);
            for (; i < a.Length; i++) total += (a[i] - b[i]) * (a[i] - b[i]);
            return total;
        }
    }

    // ---- Sprites

    /// <summary>
    /// A character or thing cut out of a screenshot, as frames of 16 x 16 pixels in the colours that sprites have. What
    /// surrounds it becomes see-through.
    /// </summary>
    /// <param name="oneFrame">Shrink it to one frame, instead of cutting it into as many as it takes.</param>
    public static ReducedPicture CutOut(PixelPicture picture, Palette palette, bool oneFrame)
    {
        var (w, h, indexes) = (picture.Width, picture.Height, picture.Indexes);
        byte around = Around(indexes, w, h);
        // Only the background that reaches the edge goes. The same colour inside the drawing stays.
        var gone = new bool[w * h];
        var next = new Queue<int>();
        void See(int x, int y) { if (x >= 0 && y >= 0 && x < w && y < h && !gone[y * w + x] && indexes[y * w + x] == around) { gone[y * w + x] = true; next.Enqueue(y * w + x); } }
        for (int x = 0; x < w; x++) { See(x, 0); See(x, h - 1); }
        for (int y = 0; y < h; y++) { See(0, y); See(w - 1, y); }
        while (next.TryDequeue(out int at)) { See(at % w - 1, at / w); See(at % w + 1, at / w); See(at % w, at / w - 1); See(at % w, at / w + 1); }
        var match = picture.Colours.Select(c => (byte)Nearest(c, palette.GameGear, 1)).ToArray();
        int left = w, top = h, right = 0, bottom = 0;
        for (int i = 0; i < gone.Length; i++)
            if (!gone[i]) (left, top, right, bottom) = (Math.Min(left, i % w), Math.Min(top, i / w), Math.Max(right, i % w + 1), Math.Max(bottom, i / w + 1));
        if (right <= left) return new(16, 16, new byte[256], palette, picture.Colours.Length, 0);
        int cw = right - left, ch = bottom - top;
        var cut = new byte[cw * ch];
        for (int y = 0; y < ch; y++) for (int x = 0; x < cw; x++) if (!gone[(top + y) * w + left + x]) cut[y * cw + x] = match[indexes[(top + y) * w + left + x]];
        double shrink = Math.Max(cw, ch) / 16.0;
        if (oneFrame && shrink > 1)
        {
            var (nw, nh) = (Math.Clamp((int)Math.Round(cw / shrink), 1, 16), Math.Clamp((int)Math.Round(ch / shrink), 1, 16));
            (cut, cw, ch) = (Shrink(cut, cw, ch, nw, nh), nw, nh);
        }
        int fw = (cw + 15) / 16 * 16, fh = (ch + 15) / 16 * 16;
        // Standing on the bottom line, so that feet are where the floor is.
        var frame = new byte[fw * fh];
        for (int y = 0; y < ch; y++) for (int x = 0; x < cw; x++) frame[(fh - ch + y) * fw + (fw - cw) / 2 + x] = cut[y * cw + x];
        return new(fw, fh, frame, palette, picture.Colours.Length, frame.Distinct().Count(i => i != 0));
    }

    // ---- Into the project

    /// <summary>A room that shows the picture, with a set of its own or added to one that exists.</summary>
    public static (Project Project, string Room) AddRoom(Project project, string name, PortedPicture picture, string? tileset)
    {
        if (tileset is null) (project, tileset) = ArtEdit.AddTileset(project, name, picture.Palette, picture.Tiles);
        else { string id = tileset; project = project.EditTileset(id, t => t with { Tiles = picture.Tiles }); }
        string room = ProjectEdit.NewId(name, project.Rooms.ContainsKey, "room");
        return (project with { Rooms = project.Rooms.Add(room, new() { Name = ProjectEdit.NewName(name, project.Rooms.Values.Select(r => r.Name)), Tileset = tileset, Width = picture.Width, Height = picture.Height, Tiles = picture.Cells }) }, room);
    }

    /// <summary>The picture as the title screen, with only the choices written over it.</summary>
    public static Project UseAsTitle(Project project, string room)
    {
        var title = project.Screens.GetValueOrDefault(ScreenKind.Title) ?? Screen.Ready(ScreenKind.Title, project.Settings.Name);
        return project with { Screens = project.Screens.SetItem(ScreenKind.Title, title with { Heading = "", Words = "", Room = room }) };
    }
}
