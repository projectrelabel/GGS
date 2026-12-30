using System.Buffers.Binary;
using System.IO.Compression;

namespace Ggs.Core;

/// <summary>
/// A decoded PNG. Indexed images keep their palette indexes, which general image libraries
/// usually throw away and which are exactly what tiles need.
/// </summary>
public sealed record PngImage(int Width, int Height, byte[]? Indexes, Rgb[]? Palette, byte[] Rgba)
{
    private static ReadOnlySpan<byte> Signature => [0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10];
    private const int MaxSide = 8192;

    public static PngImage Decode(ReadOnlySpan<byte> file)
    {
        if (!file.StartsWith(Signature)) throw new InvalidDataException("This is not a PNG file.");
        int pos = 8, width = 0, height = 0, depth = 0, colour = -1;
        Rgb[]? palette = null;
        byte[] alpha = [];
        using var packed = new MemoryStream();
        while (true)
        {
            if (pos + 12 > file.Length) throw new InvalidDataException("The PNG file is cut short.");
            uint length = BinaryPrimitives.ReadUInt32BigEndian(file[pos..]);
            if (length > file.Length - pos - 12) throw new InvalidDataException("The PNG file is cut short.");
            var type = file.Slice(pos + 4, 4);
            var data = file.Slice(pos + 8, (int)length);
            if (Crc(file.Slice(pos + 4, (int)length + 4)) != BinaryPrimitives.ReadUInt32BigEndian(file[(pos + 8 + (int)length)..]))
                throw new InvalidDataException("The PNG file is damaged.");
            pos += 12 + (int)length;
            if (type.SequenceEqual("IHDR"u8))
            {
                if (data.Length != 13) throw new InvalidDataException("The PNG header is damaged.");
                width = BinaryPrimitives.ReadInt32BigEndian(data);
                height = BinaryPrimitives.ReadInt32BigEndian(data[4..]);
                depth = data[8];
                colour = data[9];
                if (width is < 1 or > MaxSide || height is < 1 or > MaxSide)
                    throw new InvalidDataException($"Images can be at most {MaxSide} pixels on a side.");
                if (data[12] != 0) throw new InvalidDataException("Interlaced PNG files are not supported. Save it without interlacing.");
                bool known = colour is 0 or 3 && depth is 1 or 2 or 4 or 8 || colour is 2 or 4 or 6 && depth == 8;
                if (!known) throw new InvalidDataException("Only PNG files with 8 bits per channel or fewer are supported.");
            }
            else if (type.SequenceEqual("PLTE"u8))
            {
                palette = new Rgb[data.Length / 3];
                for (int i = 0; i < palette.Length; i++) palette[i] = new(data[i * 3], data[i * 3 + 1], data[i * 3 + 2]);
            }
            else if (type.SequenceEqual("tRNS"u8)) alpha = data.ToArray();
            else if (type.SequenceEqual("IDAT"u8)) packed.Write(data);
            else if (type.SequenceEqual("IEND"u8)) break;
        }
        if (colour < 0 || colour == 3 && palette is null) throw new InvalidDataException("The PNG file is incomplete.");

        int channels = colour switch { 2 => 3, 4 => 2, 6 => 4, _ => 1 };
        int stride = (width * channels * depth + 7) / 8, unit = Math.Max(1, channels * depth / 8);
        var raw = new byte[(stride + 1) * height];
        packed.Position = 0;
        using (var z = new ZLibStream(packed, CompressionMode.Decompress))
            if (z.ReadAtLeast(raw, raw.Length, throwOnEndOfStream: false) != raw.Length)
                throw new InvalidDataException("The PNG file is cut short.");
        Unfilter(raw, stride, unit, height);

        var rgba = new byte[width * height * 4];
        var indexes = colour == 3 ? new byte[width * height] : null;
        for (int y = 0; y < height; y++)
        {
            var row = raw.AsSpan(y * (stride + 1) + 1, stride);
            for (int x = 0; x < width; x++)
            {
                int o = (y * width + x) * 4;
                byte r, g, b, a = 255;
                if (colour is 0 or 3)
                {
                    int bit = x * depth, v = row[bit / 8] >> (8 - depth - bit % 8) & ((1 << depth) - 1);
                    if (colour == 3)
                    {
                        if (v >= palette!.Length) throw new InvalidDataException("The PNG uses a colour that is missing from its palette.");
                        indexes![y * width + x] = (byte)v;
                        (r, g, b) = palette[v];
                        if (v < alpha.Length) a = alpha[v];
                    }
                    else r = g = b = (byte)(v * 255 / ((1 << depth) - 1));
                }
                else if (colour == 4) { r = g = b = row[x * 2]; a = row[x * 2 + 1]; }
                else
                {
                    r = row[x * channels]; g = row[x * channels + 1]; b = row[x * channels + 2];
                    if (colour == 6) a = row[x * 4 + 3];
                }
                rgba[o] = r; rgba[o + 1] = g; rgba[o + 2] = b; rgba[o + 3] = a;
            }
        }
        return new(width, height, indexes, palette, rgba);
    }

    private static void Unfilter(byte[] raw, int stride, int unit, int height)
    {
        for (int y = 0; y < height; y++)
        {
            int start = y * (stride + 1), filter = raw[start];
            if (filter > 4) throw new InvalidDataException("The PNG file is damaged.");
            for (int i = 0; i < stride; i++)
            {
                int p = start + 1 + i;
                int left = i >= unit ? raw[p - unit] : 0;
                int up = y > 0 ? raw[p - stride - 1] : 0;
                int corner = i >= unit && y > 0 ? raw[p - stride - 1 - unit] : 0;
                raw[p] += (byte)(filter switch { 1 => left, 2 => up, 3 => (left + up) / 2, 4 => Paeth(left, up, corner), _ => 0 });
            }
        }
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    public static byte[] EncodeIndexed(int width, int height, ReadOnlySpan<byte> indexes, IReadOnlyList<Rgb> palette)
    {
        var plte = new byte[palette.Count * 3];
        for (int i = 0; i < palette.Count; i++) (plte[i * 3], plte[i * 3 + 1], plte[i * 3 + 2]) = palette[i];
        return Encode(width, height, 3, 1, indexes, plte);
    }

    public static byte[] EncodeRgba(int width, int height, ReadOnlySpan<byte> rgba) => Encode(width, height, 6, 4, rgba, null);

    private static byte[] Encode(int width, int height, byte colour, int channels, ReadOnlySpan<byte> pixels, byte[]? palette)
    {
        using var file = new MemoryStream();
        file.Write(Signature);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        header[9] = colour;
        Chunk(file, "IHDR"u8, header);
        if (palette is not null) Chunk(file, "PLTE"u8, palette);
        using var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
            for (int y = 0; y < height; y++)
            {
                z.WriteByte(0);
                z.Write(pixels.Slice(y * width * channels, width * channels));
            }
        Chunk(file, "IDAT"u8, packed.ToArray());
        Chunk(file, "IEND"u8, []);
        return file.ToArray();
    }

    private static void Chunk(Stream file, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        var body = new byte[4 + data.Length];
        type.CopyTo(body);
        data.CopyTo(body.AsSpan(4));
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        file.Write(number);
        file.Write(body);
        BinaryPrimitives.WriteUInt32BigEndian(number, Crc(body));
        file.Write(number);
    }

    private static uint Crc(ReadOnlySpan<byte> data)
    {
        uint c = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            c ^= b;
            for (int i = 0; i < 8; i++) c = (c & 1) != 0 ? 0xEDB88320 ^ c >> 1 : c >> 1;
        }
        return ~c;
    }
}

file static class RgbParts
{
    public static void Deconstruct(this Rgb c, out byte r, out byte g, out byte b) => (r, g, b) = (c.R, c.G, c.B);
}
