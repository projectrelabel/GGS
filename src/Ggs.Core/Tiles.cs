using System.Collections.Immutable;

namespace Ggs.Core;

public static class TileConverter
{
    /// <summary>Hardware layout: for each row, four bytes holding bits 0 to 3 of its eight pixels, leftmost pixel highest.</summary>
    public static byte[] ToPlanar(ReadOnlySpan<byte> pixels)
    {
        if (pixels.Length != 64) throw new ArgumentException("A tile has 64 pixels.");
        var bytes = new byte[HardwareProfile.BytesPerTile];
        for (int i = 0; i < 64; i++)
        {
            if (pixels[i] > 15) throw new ArgumentException("A tile can only use palette entries 0 to 15.");
            for (int plane = 0; plane < 4; plane++)
                if ((pixels[i] >> plane & 1) != 0) bytes[i / 8 * 4 + plane] |= (byte)(0x80 >> i % 8);
        }
        return bytes;
    }

    public static ImmutableArray<byte> Flip(ImmutableArray<byte> pixels, int width, bool x, bool y)
    {
        if (!x && !y) return pixels;
        int height = pixels.Length / width;
        var result = ImmutableArray.CreateBuilder<byte>(pixels.Length);
        for (int row = 0; row < height; row++)
            for (int col = 0; col < width; col++)
                result.Add(pixels[(y ? height - 1 - row : row) * width + (x ? width - 1 - col : col)]);
        return result.MoveToImmutable();
    }

    /// <summary>Screen map entry: tile in bits 0-8, horizontal flip in bit 9, vertical flip in bit 10.</summary>
    public static ushort MapEntry(Cell cell) =>
        cell.Index is < 0 or > 511
            ? throw new ArgumentOutOfRangeException(nameof(cell))
            : (ushort)(cell.Index | (cell.FlipX ? 0x200 : 0) | (cell.FlipY ? 0x400 : 0));

    /// <summary>Cuts an image into equal cells, left to right and top to bottom.</summary>
    public static ImmutableArray<ImmutableArray<byte>> Slice(byte[] indexes, int imageWidth, int cellWidth, int cellHeight)
    {
        int columns = imageWidth / cellWidth, rows = indexes.Length / imageWidth / cellHeight;
        var cells = ImmutableArray.CreateBuilder<ImmutableArray<byte>>(columns * rows);
        for (int cell = 0; cell < columns * rows; cell++)
        {
            var pixels = ImmutableArray.CreateBuilder<byte>(cellWidth * cellHeight);
            for (int y = 0; y < cellHeight; y++)
                for (int x = 0; x < cellWidth; x++)
                    pixels.Add(indexes[(cell / columns * cellHeight + y) * imageWidth + cell % columns * cellWidth + x]);
            cells.Add(pixels.MoveToImmutable());
        }
        return cells.MoveToImmutable();
    }
}

/// <summary>Collects tiles and stores each picture once. Background tiles also match their mirror images.</summary>
public sealed class TilePool(bool matchFlips)
{
    private readonly Dictionary<string, Cell> _known = [];
    private readonly List<ImmutableArray<byte>> _tiles = [];

    public IReadOnlyList<ImmutableArray<byte>> Tiles => _tiles;

    public Cell Add(ImmutableArray<byte> pixels)
    {
        if (_known.TryGetValue(Key(pixels), out var found)) return found;
        var cell = new Cell(_tiles.Count);
        _tiles.Add(pixels);
        _known.Add(Key(pixels), cell);
        if (matchFlips)
            foreach (var (x, y) in new[] { (true, false), (false, true), (true, true) })
                _known.TryAdd(Key(TileConverter.Flip(pixels, 8, x, y)), new(cell.Index, x, y));
        return cell;
    }

    /// <summary>A place that nothing else shares, for a tile whose picture changes during the game.</summary>
    public Cell AddApart(ImmutableArray<byte> pixels)
    {
        _tiles.Add(pixels);
        return new(_tiles.Count - 1);
    }

    public byte[] ToBytes() => [.. _tiles.SelectMany(t => TileConverter.ToPlanar(t.AsSpan()))];

    private static string Key(ImmutableArray<byte> pixels) => string.Create(pixels.Length, pixels, (s, p) =>
    {
        for (int i = 0; i < s.Length; i++) s[i] = (char)p[i];
    });
}
