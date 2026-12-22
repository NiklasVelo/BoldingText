using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;

namespace BoldingText.Core.Recognition;

/// <summary>
/// What text recognition gets to see: a copy of the screen without everything that must not be read. Enlarged, because
/// recognition is made for photographed text and misses much at the size of text on a screen. Held in memory only.
/// </summary>
public sealed class RecognitionPicture
{
    private const double Enlargement = 2;

    private readonly double _factor;
    private readonly PixelRect _origin;

    private RecognitionPicture(PixelRect origin, int width, int height, double factor, byte[] pixels) =>
        (_origin, Width, Height, _factor, Pixels) = (origin, width, height, factor, pixels);

    public int Width { get; }

    public int Height { get; }

    /// <summary>Four bytes per pixel (blue, green, red, and 255 for opaque), row by row from the top.</summary>
    public byte[] Pixels { get; }

    /// <param name="image">The screen. It is not changed.</param>
    /// <param name="map">What may be read.</param>
    /// <param name="hidden">Areas covered by other windows. Their content belongs to somebody else.</param>
    /// <param name="maximumSide">The longest side text recognition accepts.</param>
    public static RecognitionPicture Create(
        ScreenImage image, SurfaceMap map, IReadOnlyList<PixelRect> hidden, int maximumSide)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(hidden);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumSide);

        var visible = new bool[image.Width * image.Height];
        if (map.IsCertain)
        {
            Mark(map.Readable, true);
            Mark(map.Protected, false);
            Mark(hidden, false);
        }

        // Erased areas get the colour of most pixels: hard edges could look like letters.
        var filler = FindMainColor(image, visible);
        var clean = new Rgb[visible.Length];
        for (var i = 0; i < clean.Length; i++)
        {
            clean[i] = visible[i] ? image[image.Left + (i % image.Width), image.Top + (i / image.Width)] : filler;
        }

        var factor = Math.Min(Enlargement, maximumSide / (double)Math.Max(image.Width, image.Height));
        var (width, height) = (Math.Max(1, (int)(image.Width * factor)), Math.Max(1, (int)(image.Height * factor)));
        return new RecognitionPicture(
            image.Bounds, width, height, factor, Resize(clean, image.Width, image.Height, width, height, factor));

        void Mark(IReadOnlyList<PixelRect> areas, bool value)
        {
            foreach (var area in areas)
            {
                var part = PixelArea.Around(area, image);
                for (var y = part.Top; y < part.Bottom; y++)
                {
                    Array.Fill(visible, value, ((y - image.Top) * image.Width) + part.Left - image.Left, part.Width);
                }
            }
        }
    }

    /// <summary>The place on the screen of something found in this picture.</summary>
    public PixelRect ToScreen(PixelRect found) => new(
        _origin.Left + (found.Left / _factor),
        _origin.Top + (found.Top / _factor),
        found.Width / _factor,
        found.Height / _factor);

    public override string ToString() => $"{nameof(RecognitionPicture)} ({Width} x {Height})";

    private static Rgb FindMainColor(ScreenImage image, bool[] visible)
    {
        var counts = new Dictionary<Rgb, int>();
        for (var i = 0; i < visible.Length; i++)
        {
            if (visible[i])
            {
                var color = image[image.Left + (i % image.Width), image.Top + (i / image.Width)];
                counts[color] = counts.GetValueOrDefault(color) + 1;
            }
        }

        return counts.Count == 0 ? new Rgb(255, 255, 255) : counts.MaxBy(entry => entry.Value).Key;
    }

    /// <summary>Blends between the nearest four pixels.</summary>
    private static byte[] Resize(Rgb[] source, int sourceWidth, int sourceHeight, int width, int height, double factor)
    {
        var result = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            var (top, bottom, down) = Locate(y, sourceHeight);
            for (var x = 0; x < width; x++)
            {
                var (left, right, along) = Locate(x, sourceWidth);
                var (a, b) = (source[(top * sourceWidth) + left], source[(top * sourceWidth) + right]);
                var (c, d) = (source[(bottom * sourceWidth) + left], source[(bottom * sourceWidth) + right]);
                var i = ((y * width) + x) * 4;
                result[i] = Blend(a.B, b.B, c.B, d.B);
                result[i + 1] = Blend(a.G, b.G, c.G, d.G);
                result[i + 2] = Blend(a.R, b.R, c.R, d.R);
                result[i + 3] = 255;

                byte Blend(byte a, byte b, byte c, byte d) => (byte)Math.Round(
                    (((a * (1 - along)) + (b * along)) * (1 - down)) + (((c * (1 - along)) + (d * along)) * down));
            }
        }

        return result;

        (int First, int Second, double Share) Locate(int position, int size)
        {
            var exact = Math.Clamp(((position + 0.5) / factor) - 0.5, 0, size - 1);
            var first = (int)exact;
            return (first, Math.Min(first + 1, size - 1), exact - first);
        }
    }
}
