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
