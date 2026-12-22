using System.Runtime.InteropServices;
using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;

namespace BoldingText.Core.Recognition;

/// <summary>
/// What text recognition gets to see: a copy of the window without what other windows cover. Enlarged, because recognition
/// is made for photographed text and misses much at the size of text on a screen. Held in memory only.
/// </summary>
public sealed class RecognitionPicture
{
    private const double Enlargement = 2;

    /// <summary>More pixels take long and help little: text on such large pictures is large, too.</summary>
    private const double MaximumPixels = 10e6;

    private readonly double _factor;
    private readonly PixelRect _origin;

    private RecognitionPicture(PixelRect origin, int width, int height, double factor, byte[] pixels) =>
        (_origin, Width, Height, _factor, Pixels) = (origin, width, height, factor, pixels);

    public int Width { get; }

    public int Height { get; }

    /// <summary>Four bytes per pixel (blue, green, red, and 255 for opaque), row by row from the top.</summary>
    public byte[] Pixels { get; }

    /// <param name="image">The screen. It is not changed.</param>
    /// <param name="hidden">Areas covered by other windows. Their content belongs to these.</param>
    /// <param name="maximumSide">The longest side text recognition accepts.</param>
    public static RecognitionPicture Create(ScreenImage image, IReadOnlyList<PixelRect> hidden, int maximumSide)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(hidden);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumSide);
        var source = new uint[image.Width * image.Height];
        for (var y = 0; y < image.Height; y++)
        {
            MemoryMarshal.Cast<byte, uint>(image.GetRow(image.Left, image.Top + y, image.Width))
                .CopyTo(source.AsSpan(y * image.Width));
        }

        var areas = hidden.Select(area => PixelArea.Around(area, image)).Where(area => !area.IsEmpty).ToList();
        if (areas.Count > 0)
        {
            // They get the colour of most pixels: hard edges could look like letters.
            var filler = FindMainColor(source);
            foreach (var area in areas)
            {
                for (var y = area.Top; y < area.Bottom; y++)
                {
                    Array.Fill(source, filler, ((y - image.Top) * image.Width) + area.Left - image.Left, area.Width);
                }
            }
        }

        var factor = Math.Min(
            Math.Min(Enlargement, maximumSide / (double)Math.Max(image.Width, image.Height)),
            Math.Sqrt(MaximumPixels / source.Length));
        var (width, height) = (Math.Max(1, (int)(image.Width * factor)), Math.Max(1, (int)(image.Height * factor)));
        return new RecognitionPicture(
            image.Bounds, width, height, factor, Resize(source, image.Width, image.Height, width, height, factor));
    }

    /// <summary>The place on the screen of something found in this picture.</summary>
    public PixelRect ToScreen(PixelRect found) => new(
        _origin.Left + (found.Left / _factor),
        _origin.Top + (found.Top / _factor),
        found.Width / _factor,
        found.Height / _factor);

    public override string ToString() => $"{nameof(RecognitionPicture)} ({Width} x {Height})";

    private static uint FindMainColor(uint[] pixels)
    {
        // Not every pixel is needed to find the most frequent colour.
        var counts = new Dictionary<uint, int>();
        for (var i = 0; i < pixels.Length; i += 7)
        {
            counts[pixels[i]] = counts.GetValueOrDefault(pixels[i]) + 1;
        }

        return counts.MaxBy(entry => entry.Value).Key;
    }

    /// <summary>Blends between the nearest four pixels. In whole numbers and on all processors: it runs over millions.</summary>
    private static byte[] Resize(uint[] source, int sourceWidth, int sourceHeight, int width, int height, double factor)
    {
        var result = new byte[width * height * 4];
        var columns = Enumerable.Range(0, width).Select(x => Locate(x, sourceWidth)).ToArray();
        Parallel.For(0, height, y =>
        {
            var (top, bottom, down) = Locate(y, sourceHeight);
            var target = MemoryMarshal.Cast<byte, uint>(result.AsSpan(y * width * 4, width * 4));
            for (var x = 0; x < width; x++)
            {
                var (left, right, along) = columns[x];
                var upper = Blend(source[(top * sourceWidth) + left], source[(top * sourceWidth) + right], along);
                var lower = Blend(source[(bottom * sourceWidth) + left], source[(bottom * sourceWidth) + right], along);
                target[x] = Blend(upper, lower, down) | 0xFF000000;
            }
        });
        return result;

        (int First, int Second, uint Share) Locate(int position, int size)
        {
            var exact = Math.Clamp(((position + 0.5) / factor) - 0.5, 0, size - 1);
            var first = (int)exact;
            return (first, Math.Min(first + 1, size - 1), (uint)Math.Round((exact - first) * 256));
        }

        // Two colour channels at once.
        static uint Blend(uint first, uint second, uint share)
        {
            const uint odd = 0x00FF00FF;
            var low = ((((first & odd) * (256 - share)) + ((second & odd) * share)) >> 8) & odd;
            var high = (((first >> 8) & 0xFF) * (256 - share)) + (((second >> 8) & 0xFF) * share);
            return low | (high & 0xFF00);
        }
    }
}
