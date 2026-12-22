using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;

namespace BoldingText.Core.Recognition;

/// <summary>Pixels to put on the screen, in physical screen pixels.</summary>
/// <param name="Area">Whole pixels.</param>
/// <param name="Pixels">Four bytes each (blue, green, red, 255), row by row.</param>
public sealed record PixelPatch(PixelRect Area, byte[] Pixels)
{
    public override string ToString() => $"{nameof(PixelPatch)} ({Area.Width} x {Area.Height})";
}

/// <summary>
/// Makes letters bolder by widening their own strokes. Nothing is written anew, so a letter that was recognised wrongly
/// still looks as it did, and the font need not be known.
/// </summary>
public static class LetterThickener
{
    /// <summary>How many pixels each stroke gets wider.</summary>
    /// <param name="height">Height of the tallest word of the line in pixels.</param>
    /// <param name="weight">Weight of the emphasis: 600, 700 or 900.</param>
    public static double GetWidth(double height, int weight) => weight switch
    {
        >= 900 => Math.Max(1.5, height * 0.12),
        >= 700 => Math.Max(1, height * 0.08),
        _ => Math.Max(0.6, height * 0.05),
    };

    /// <param name="image">The screen without the overlay.</param>
    /// <param name="letters">The letters, exact to the column.</param>
    /// <param name="background">The colour behind them.</param>
    /// <param name="width">How many pixels to add to each stroke, on its right.</param>
    public static PixelPatch Thicken(ScreenImage image, PixelArea letters, Rgb background, double width)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        var reach = (int)Math.Ceiling(width);
        var right = Math.Min(letters.Right + reach, image.Left + image.Width);
        var columns = right - letters.Left;
        var pixels = new byte[columns * letters.Height * 4];
        for (var y = letters.Top; y < letters.Bottom; y++)
        {
            for (var x = letters.Left; x < right; x++)
            {
                var original = image[x, y];
                var (red, green, blue) = (original.R - background.R, original.G - background.G, original.B - background.B);

                // Only from the letters themselves; the one before keeps its shape.
                for (var step = 1; step <= reach && x - step >= letters.Left; step++)
                {
                    if (x - step < letters.Right)
                    {
                        var share = Math.Min(1, width - step + 1);
                        var other = image[x - step, y];
                        red = Stronger(red, (other.R - background.R) * share);
                        green = Stronger(green, (other.G - background.G) * share);
                        blue = Stronger(blue, (other.B - background.B) * share);
                    }
                }

                var i = (((y - letters.Top) * columns) + x - letters.Left) * 4;
                pixels[i] = (byte)(background.B + blue);
                pixels[i + 1] = (byte)(background.G + green);
                pixels[i + 2] = (byte)(background.R + red);
                pixels[i + 3] = 255;
            }
        }

        return new PixelPatch(new PixelRect(letters.Left, letters.Top, columns, letters.Height), pixels);

        // Each colour channel on its own keeps the coloured edges of smoothed text.
        static int Stronger(int now, double other) => Math.Abs(other) > Math.Abs(now) ? (int)other : now;
    }
}
