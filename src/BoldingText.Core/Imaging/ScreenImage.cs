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

    /// <summary>The same picture with places relative to another point, such as the corner of its window.</summary>
    public ScreenImage Offset(int x, int y) => new(Left + x, Top + y, Width, Height, _pixels);

    /// <summary>Copies a part.</summary>
    /// <exception cref="ArgumentException">Nothing of the area is in the picture.</exception>
    public ScreenImage Crop(PixelRect area)
    {
        var part = PixelArea.Around(area, this);
        if (part.IsEmpty)
        {
            throw new ArgumentException("The area lies outside of the picture.", nameof(area));
        }

        var pixels = new byte[part.Width * part.Height * 4];
        for (var y = part.Top; y < part.Bottom; y++)
        {
            GetRow(part.Left, y, part.Width).CopyTo(pixels.AsSpan((y - part.Top) * part.Width * 4));
        }

        return new ScreenImage(part.Left, part.Top, part.Width, part.Height, pixels);
    }

    /// <summary>The four bytes of each pixel in a part of a row.</summary>
    public ReadOnlySpan<byte> GetRow(int left, int y, int width) =>
        _pixels.AsSpan((((y - Top) * Width) + left - Left) * 4, width * 4);

    /// <summary>Whether an area looks exactly the same in another picture of the same place.</summary>
    public bool IsSameIn(ScreenImage other, PixelArea area)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (other.Bounds != Bounds)
        {
            return false;
        }

        for (var y = area.Top; y < area.Bottom; y++)
        {
            if (!GetRow(area.Left, y, area.Width).SequenceEqual(other.GetRow(area.Left, y, area.Width)))
            {
                return false;
            }
        }

        return true;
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
