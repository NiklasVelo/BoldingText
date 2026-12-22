using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;

namespace BoldingText.Core.Recognition;

/// <summary>Strokes to put on the screen, in physical pixels. Everything else in the area is transparent.</summary>
/// <param name="Area">Whole pixels.</param>
/// <param name="Pixels">
/// Four bytes each (blue, green, red, opacity), row by row. The colours are already multiplied by the opacity.
/// </param>
public sealed record PixelPatch(PixelRect Area, byte[] Pixels)
{
    public override string ToString() => $"{nameof(PixelPatch)} ({Area.Width} x {Area.Height})";
}

/// <summary>
/// Makes letters bolder by widening their own strokes. Nothing is written anew, so a letter that was recognised wrongly
/// still looks as it did, and the font need not be known. Only what is added is drawn: the original letters and whatever
/// moves behind them stay visible.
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
    /// <param name="ink">The letters' colour and what belongs to them.</param>
    /// <param name="width">How many pixels to add to each stroke, on its right.</param>
    public static PixelPatch Thicken(ScreenImage image, PixelArea letters, LetterInk ink, double width)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(ink);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        var reach = (int)Math.Ceiling(width);
        var right = Math.Min(letters.Right + reach, image.Left + image.Width);
        var columns = right - letters.Left;
        var pixels = new byte[columns * letters.Height * 4];
        for (var y = letters.Top; y < letters.Bottom; y++)
        {
            for (var x = letters.Left; x < right; x++)
            {
                var original = ink.GetShare(image[x, y]);
                var wanted = original;

                // Only from the letters themselves; the one before keeps its shape.
                for (var step = 1; step <= reach && x - step >= letters.Left; step++)
                {
                    if (x - step < letters.Right)
                    {
                        wanted = Math.Max(wanted, ink.GetShare(image[x - step, y]) * Math.Min(1, width - step + 1));
                    }
                }

                if (wanted <= original)
                {
                    continue;
                }

                // Lies on top of the original, which already has a part of the colour.
                var opacity = (wanted - original) / (1 - original);
                var i = (((y - letters.Top) * columns) + x - letters.Left) * 4;
                pixels[i] = (byte)(ink.Text.B * opacity);
                pixels[i + 1] = (byte)(ink.Text.G * opacity);
                pixels[i + 2] = (byte)(ink.Text.R * opacity);
                pixels[i + 3] = (byte)(255 * opacity);
            }
        }

        return new PixelPatch(new PixelRect(letters.Left, letters.Top, columns, letters.Height), pixels);
    }
}

/// <summary>Tells the pixels of letters from what lies behind them.</summary>
/// <param name="Text">The colour of the letters.</param>
/// <param name="Background">The colour behind them; null if there is a picture or something that moves.</param>
public sealed record LetterInk(Rgb Text, Rgb? Background)
{
    /// <summary>A pixel belongs to a letter from this share on.</summary>
    private const double Threshold = 0.3;

    /// <summary>On a picture, nobody knows what lies behind a smoothed edge. Only colours close to the text count.</summary>
    private const double Reach = 110;

    /// <summary>How much of a pixel the letter fills, from 0 to 1.</summary>
    public double GetShare(Rgb pixel) => Background is { } background
        ? Math.Min(1, pixel.DistanceTo(background) / (double)Math.Max(1, Text.DistanceTo(background)))
        : Math.Clamp((Reach - pixel.DistanceTo(Text)) / (Reach - 30), 0, 1);

    public bool Contains(Rgb pixel) => GetShare(pixel) >= Threshold;
}
