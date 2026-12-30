using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Ggs.App.Services;

public static class Pictures
{
    /// <summary>Keeps PNG and JPEG files as they are, turns anything else readable into PNG, and shrinks very large pictures.</summary>
    public static (byte[] Data, string Extension, int Width, int Height)? Normalise(byte[] bytes)
    {
        const int limit = 4096;
        try
        {
            using var picture = new Bitmap(new MemoryStream(bytes));
            var size = picture.PixelSize;
            string? extension = bytes is [0x89, 0x50, 0x4E, 0x47, ..] ? ".png" : bytes is [0xFF, 0xD8, ..] ? ".jpg" : null;
            if (extension is not null && size.Width <= limit && size.Height <= limit) return (bytes, extension, size.Width, size.Height);
            double shrink = Math.Min(1, (double)limit / Math.Max(size.Width, size.Height));
            var target = new PixelSize(Math.Max(1, (int)(size.Width * shrink)), Math.Max(1, (int)(size.Height * shrink)));
            using var scaled = picture.CreateScaledBitmap(target, BitmapInterpolationMode.HighQuality);
            var output = new MemoryStream();
            scaled.Save(output, new PngBitmapEncoderOptions());
            return (output.ToArray(), ".png", target.Width, target.Height);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or IOException) { return null; }
    }

    /// <summary>The pixels of any picture file, or null if it is not one.</summary>
    public static unsafe Ggs.Core.Editing.SourcePicture? Read(byte[] bytes)
    {
        try
        {
            // PNG files are read by GGS itself, because the general reader rounds colours next to see-through pixels.
            if (bytes is [0x89, 0x50, 0x4E, 0x47, ..] && Ggs.Core.PngImage.Decode(bytes) is var png) return new(png.Width, png.Height, png.Rgba);
        }
        catch (InvalidDataException) { } // an unusual PNG; the general reader may still know it
        try
        {
            using var picture = WriteableBitmap.Decode(new MemoryStream(bytes));
            using var frame = picture.Lock();
            var (w, h) = (frame.Size.Width, frame.Size.Height);
            var rgba = new byte[w * h * 4];
            bool swapped = frame.Format == PixelFormat.Bgra8888;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var from = (byte*)frame.Address + y * frame.RowBytes + x * 4;
                    int to = (y * w + x) * 4;
                    (rgba[to], rgba[to + 1], rgba[to + 2], rgba[to + 3]) = (from[swapped ? 2 : 0], from[1], from[swapped ? 0 : 2], from[3]);
                }
            return new(w, h, rgba);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or IOException) { return null; }
    }

    public static WriteableBitmap Create(int width, int height) => new(new(width, height), new(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);

    public static unsafe void Fill(WriteableBitmap bitmap, ReadOnlySpan<uint> pixels)
    {
        using var frame = bitmap.Lock();
        int width = frame.Size.Width;
        for (int y = 0; y < frame.Size.Height; y++)
            pixels.Slice(y * width, width).CopyTo(new Span<uint>((byte*)frame.Address + y * frame.RowBytes, width));
    }

    public static WriteableBitmap From(ReadOnlySpan<uint> pixels, int width, int height)
    {
        var bitmap = Create(width, height);
        Fill(bitmap, pixels);
        return bitmap;
    }
}
