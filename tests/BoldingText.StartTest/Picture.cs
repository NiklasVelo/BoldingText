namespace BoldingText.StartTest;

/// <summary>Pixels of a part of the screen: four bytes each (blue, green, red, unused), row by row.</summary>
internal sealed record Picture(int Width, int Height, byte[] Pixels)
{
    /// <summary>Smaller differences in a colour channel do not count, such as rounding while drawing.</summary>
    private const int Tolerance = 40;

    public Picture Crop(int left, int top, int width, int height)
    {
        if (left < 0 || top < 0 || width <= 0 || height <= 0 || left + width > Width || top + height > Height)
        {
            throw new ArgumentException("The area is not inside the picture.");
        }

        var pixels = new byte[width * height * 4];
        for (var row = 0; row < height; row++)
        {
            Array.Copy(Pixels, (((top + row) * Width) + left) * 4, pixels, row * width * 4, width * 4);
        }

        return new Picture(width, height, pixels);
    }

    /// <summary>Share of pixels that clearly differ, from 0 to 1.</summary>
    public double DifferenceTo(Picture other)
    {
        if (Width != other.Width || Height != other.Height)
        {
            throw new ArgumentException("The pictures differ in size.", nameof(other));
        }

        var different = 0;
        for (var i = 0; i < Pixels.Length; i += 4)
        {
            if (Math.Abs(Pixels[i] - other.Pixels[i]) > Tolerance
                || Math.Abs(Pixels[i + 1] - other.Pixels[i + 1]) > Tolerance
                || Math.Abs(Pixels[i + 2] - other.Pixels[i + 2]) > Tolerance)
            {
                different++;
            }
        }

        return (double)different / (Width * Height);
    }

    /// <summary>Average darkness, from 0 (white) to 1 (black). On a white background, bolder text gives more.</summary>
    public double Ink()
    {
        long sum = 0;
        for (var i = 0; i < Pixels.Length; i += 4)
        {
            sum += (3 * 255) - Pixels[i] - Pixels[i + 1] - Pixels[i + 2];
        }

        return sum / (3.0 * 255 * Width * Height);
    }

    /// <summary>The colour of most pixels, as 0xRRGGBB.</summary>
    public int MainColor()
    {
        var counts = new Dictionary<int, int>();
        for (var i = 0; i < Pixels.Length; i += 4)
        {
            var color = (Pixels[i + 2] << 16) | (Pixels[i + 1] << 8) | Pixels[i];
            counts[color] = counts.GetValueOrDefault(color) + 1;
        }

        return counts.MaxBy(entry => entry.Value).Key;
    }
}
