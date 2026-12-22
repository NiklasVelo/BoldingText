using BoldingText.Core.Geometry;

namespace BoldingText.Core.Imaging;

/// <summary>A copy of a part of the screen. Coordinates are physical screen pixels. Held in memory only.</summary>
public sealed class ScreenImage
{
    private readonly byte[] _pixels;

    /// <param name="left">Screen position of the first column.</param>
    /// <param name="top">Screen position of the first row.</param>
    /// <param name="width">Number of columns.</param>
    /// <param name="height">Number of rows.</param>
    /// <param name="pixels">Four bytes per pixel (blue, green, red, unused), row by row from the top.</param>
    public ScreenImage(int left, int top, int width, int height, byte[] pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, width * height * 4, nameof(pixels));
        (Left, Top, Width, Height, _pixels) = (left, top, width, height, pixels);
    }

    public int Left { get; }

    public int Top { get; }

    public int Width { get; }

    public int Height { get; }

    public PixelRect Bounds => new(Left, Top, Width, Height);

    public Rgb this[int x, int y]
    {
        get
        {
            var i = (((y - Top) * Width) + (x - Left)) * 4;
            return new Rgb(_pixels[i + 2], _pixels[i + 1], _pixels[i]);
        }
    }

    /// <summary>Erases an area, so that nothing later can depend on what was there.</summary>
    public void Blank(PixelRect area)
    {
        var part = PixelArea.Around(area, this);
        for (var y = part.Top; y < part.Bottom; y++)
        {
            Array.Clear(_pixels, (((y - Top) * Width) + (part.Left - Left)) * 4, Math.Max(0, part.Width) * 4);
        }
    }

    public override string ToString() => $"{nameof(ScreenImage)} ({Width} x {Height})";
}

/// <summary>Whole pixels inside an image; right and bottom are exclusive.</summary>
public readonly record struct PixelArea(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;

    public int Height => Bottom - Top;

    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>All pixels touched by the rectangle, as far as the image has them.</summary>
    public static PixelArea Around(PixelRect rect, ScreenImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var inside = rect.Intersect(image.Bounds);
        return inside.IsEmpty
            ? default
            : new PixelArea(
                (int)Math.Floor(inside.Left),
                (int)Math.Floor(inside.Top),
                (int)Math.Ceiling(inside.Right),
                (int)Math.Ceiling(inside.Bottom));
    }
}
