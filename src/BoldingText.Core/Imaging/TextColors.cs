using System.Globalization;

namespace BoldingText.Core.Imaging;

/// <summary>
/// Finds out the colours of text from its pixels. Programs report colours unreliably (some always say black), so a
/// reported colour is used only if the pixels agree with it.
/// </summary>
public static class TextColors
{
    /// <summary>A plain background fills at least this share of a line, even with bold text on it.</summary>
    public const double MinimumBackgroundShare = 0.5;

    /// <summary>Text that differs less from its background is not touched.</summary>
    public const int MinimumContrast = 80;

    private const int Tolerance = 40;

    /// <summary>Everything the decisions about a line's colours depend on, for finding problems.</summary>
    public static string Describe(ScreenImage image, PixelArea area, Rgb? reported)
    {
        if (area.IsEmpty)
        {
            return "outside the picture";
        }

        var (background, share) = MeasureBackground(image, area);
        var strongest = FindStrongest(image, area, background);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"background {background} fills {share:P0} (needs {MinimumBackgroundShare:P0}), strongest {strongest}, contrast {strongest.DistanceTo(background)} (needs {MinimumContrast}), reported {(reported is { } color ? color : "none")}");
    }

    /// <summary>The single colour behind the text, or null if there is a picture, a gradient or several colours.</summary>
    public static Rgb? FindBackground(ScreenImage image, PixelArea area, double minimumShare = MinimumBackgroundShare)
    {
        var (color, share) = MeasureBackground(image, area);
        return share > 0 && share >= minimumShare ? color : null;
    }

    /// <summary>The most frequent colour and the share of the area it fills, from 0 to 1.</summary>
    public static (Rgb Color, double Share) MeasureBackground(ScreenImage image, PixelArea area)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (area.IsEmpty)
        {
            return default;
        }

        var counts = new Dictionary<Rgb, int>();
        Rgb best = default;
        var most = 0;
        for (var y = area.Top; y < area.Bottom; y++)
        {
            for (var x = area.Left; x < area.Right; x++)
            {
                var color = image[x, y];
                var count = counts.GetValueOrDefault(color) + 1;
                counts[color] = count;
                if (count > most)
                {
                    (best, most) = (color, count);
                }
            }
        }

        return (best, most / ((double)area.Width * area.Height));
    }

    /// <summary>
    /// The colour of the text, or null if it is not certain. Thin strokes are drawn paler than their colour, which is
    /// why a matching reported colour is preferred to the strongest one found.
    /// </summary>
    public static Rgb? FindForeground(ScreenImage image, PixelArea area, Rgb background, Rgb? reported)
    {
        var strongest = FindStrongest(image, area, background);
        if (reported is { } color && IsPlausible(strongest, background, color))
        {
            return color;
        }

        if (strongest.DistanceTo(background) < MinimumContrast)
        {
            return null;
        }

        // A colour that is really used fills more than a few stray pixels.
        var same = 0;
        for (var y = area.Top; y < area.Bottom; y++)
        {
            for (var x = area.Left; x < area.Right; x++)
            {
                same += image[x, y].DistanceTo(strongest) <= Tolerance / 2 ? 1 : 0;
            }
        }

        return same >= 4 ? strongest : null;
    }

    /// <summary>The pixel colour that differs most from the background.</summary>
    public static Rgb FindStrongest(ScreenImage image, PixelArea area, Rgb background)
    {
        ArgumentNullException.ThrowIfNull(image);
        var strongest = background;
        var most = 0;
        for (var y = area.Top; y < area.Bottom; y++)
        {
            for (var x = area.Left; x < area.Right; x++)
            {
                var distance = image[x, y].DistanceTo(background);
                if (distance > most)
                {
                    (strongest, most) = (image[x, y], distance);
                }
            }
        }

        return strongest;
    }

    /// <summary>
    /// Colours the text could have on a picture or something that moves, where no single colour lies behind it. Letters are
    /// filled with one colour, so it is among the most frequent ones, and most of the rest differs clearly from it.
    /// </summary>
    public static IReadOnlyList<Rgb> FindOnPicture(ScreenImage image, PixelArea area)
    {
        ArgumentNullException.ThrowIfNull(image);
        const int candidates = 4;
        const double minimumShare = 0.06;
        const double maximumShare = 0.55;
        if (area.IsEmpty)
        {
            return [];
        }

        // Similar colours count together.
        var groups = new Dictionary<int, (int Count, int Red, int Green, int Blue)>();
        for (var y = area.Top; y < area.Bottom; y++)
        {
            for (var x = area.Left; x < area.Right; x++)
            {
                var color = image[x, y];
                var key = (color.R >> 4 << 8) | (color.G >> 4 << 4) | (color.B >> 4);
                var (count, red, green, blue) = groups.GetValueOrDefault(key);
                groups[key] = (count + 1, red + color.R, green + color.G, blue + color.B);
            }
        }

        var pixels = area.Width * area.Height;
        return
        [
            .. groups.Values
                .OrderByDescending(group => group.Count)
                .Take(candidates)
                .Where(group => group.Count >= pixels * minimumShare)
                .Select(group => new Rgb(
                    (byte)(group.Red / group.Count), (byte)(group.Green / group.Count), (byte)(group.Blue / group.Count)))
                .Where(IsDistinct),
        ];

        bool IsDistinct(Rgb text)
        {
            var (same, different) = (0, 0);
            for (var y = area.Top; y < area.Bottom; y++)
            {
                for (var x = area.Left; x < area.Right; x++)
                {
                    var distance = image[x, y].DistanceTo(text);
                    same += distance <= Tolerance ? 1 : 0;
                    different += distance >= MinimumContrast ? 1 : 0;
                }
            }

            return same <= pixels * maximumShare && different >= pixels * 0.4;
        }
    }

    /// <summary>
    /// Whether smoothed text of the given colour can have <paramref name="strongest"/> as its strongest pixel: in every
    /// channel between background and text colour, and not much paler overall.
    /// </summary>
    public static bool IsPlausible(Rgb strongest, Rgb background, Rgb text)
    {
        var contrast = text.DistanceTo(background);
        return contrast >= MinimumContrast
            && strongest.DistanceTo(background) >= contrast * 0.45
            && Between(strongest.R, background.R, text.R)
            && Between(strongest.G, background.G, text.G)
            && Between(strongest.B, background.B, text.B);

        static bool Between(byte value, byte first, byte second) =>
            value >= Math.Min(first, second) - Tolerance && value <= Math.Max(first, second) + Tolerance;
    }
}
