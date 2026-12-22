using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;

namespace BoldingText.Core.Tracking;

/// <summary>
/// What a word looked like when it was read, pixel by pixel. Tells whether the same word still stands there, or where it has
/// gone, without asking the program. Holds no text, but a small picture of it, in memory only.
/// </summary>
/// <remarks>
/// The strokes of the letters decide. What moves behind them does not matter if the emphasis lets it shine through.
/// Otherwise the background has to stay the same too, because it is painted over.
/// </remarks>
public sealed class WordPrint
{
    /// <summary>Smaller differences in a colour channel do not count, such as rounding while drawing.</summary>
    private const int Tolerance = 40;

    /// <summary>Fewer changed pixels in one letter are not a change.</summary>
    private const int StrayPixels = 5;

    private const int Probes = 24;

    private readonly Rgb[] _colors;
    private readonly Kind[] _kinds;
    private readonly int[] _strokes;
    private readonly int _segment;
    private readonly Rgb _text;
    private readonly bool _needsBackground;

    private WordPrint(PixelArea area, Rgb[] colors, Kind[] kinds, int[] strokes, Rgb text, bool needsBackground)
    {
        (Area, _colors, _kinds, _strokes, _text, _needsBackground) = (area, colors, kinds, strokes, text, needsBackground);

        // About as wide as a letter, so that one exchanged letter is not lost among many.
        _segment = Math.Max(4, area.Height / 2);
    }

    private enum Kind : byte
    {
        /// <summary>A smoothed edge, or anything behind the text if that is not one colour.</summary>
        Other,
        Stroke,
        Background,
    }

    /// <summary>Where it was taken: the word and a little around it, so that a letter added to it is noticed.</summary>
    public PixelArea Area { get; }

    /// <summary>The number of pixels in the strokes. More make a word easier to tell from others.</summary>
    public int Strokes => _strokes.Length;

    /// <param name="image">The screen without the emphasis.</param>
    /// <param name="word">The place of the word.</param>
    /// <param name="text">The colour of the letters.</param>
    /// <param name="background">The colour behind them; null if there is a picture.</param>
    /// <param name="needsBackground">Whether the emphasis paints over the background.</param>
    /// <returns>Null if there are no strokes to recognise the word by.</returns>
    public static WordPrint? Take(ScreenImage image, PixelRect word, Rgb text, Rgb? background, bool needsBackground)
    {
        ArgumentNullException.ThrowIfNull(image);
        var margin = Math.Max(4, Math.Round(word.Height * 0.2));
        var area = PixelArea.Around(
            new PixelRect(word.Left - margin, word.Top, word.Width + (2 * margin), word.Height), image);
        if (area.IsEmpty)
        {
            return null;
        }

        var colors = new Rgb[area.Width * area.Height];
        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = image[area.Left + (i % area.Width), area.Top + (i / area.Width)];
        }

        var kinds = new Kind[colors.Length];
        var contrast = background is { } behind ? colors.Max(color => color.DistanceTo(behind)) : 0;
        var strokes = new List<int>();
        for (var i = 0; i < colors.Length; i++)
        {
            kinds[i] = background is not { } plain ? (colors[i].DistanceTo(text) <= Tolerance ? Kind.Stroke : Kind.Other)
                : colors[i].DistanceTo(plain) <= Math.Min(Tolerance / 2, contrast / 4) ? Kind.Background
                : colors[i].DistanceTo(plain) >= contrast * 0.55 ? Kind.Stroke
                : Kind.Other;
            if (kinds[i] == Kind.Stroke)
            {
                strokes.Add(i);
            }
        }

        return strokes.Count < 4 ? null : new WordPrint(area, colors, kinds, [.. strokes], text, needsBackground);
    }

    /// <summary>Whether the word stands in another picture, moved by some pixels.</summary>
    public bool Matches(ScreenImage image, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (!IsInside(image, x, y))
        {
            return false;
        }

        Span<int> added = stackalloc int[Math.Min(Area.Width, 2048)];
        added.Clear();
        var (background, changed) = (0, 0);
        for (var start = 0; start < Area.Width; start += _segment)
        {
            var (strokes, lost) = (0, 0);
            for (var column = start; column < Math.Min(start + _segment, Area.Width); column++)
            {
                for (var row = 0; row < Area.Height; row++)
                {
                    var i = (row * Area.Width) + column;
                    if (_kinds[i] == Kind.Other)
                    {
                        continue;
                    }

                    var now = image[Area.Left + x + column, Area.Top + y + row];
                    var isSame = now.DistanceTo(_colors[i]) <= Tolerance;
                    if (_kinds[i] == Kind.Stroke)
                    {
                        strokes++;
                        lost += isSame ? 0 : 1;
                        continue;
                    }

                    background++;
                    if (!isSame)
                    {
                        changed++;
                        if (column < added.Length && (_needsBackground || now.DistanceTo(_text) < now.DistanceTo(_colors[i])))
                        {
                            added[column]++;
                        }
                    }
                }
            }

            if (lost > Math.Max(3, strokes / 4))
            {
                return false;
            }
        }

        // If most of the background is different, something moves behind the word, and a part of that can have its colour.
        return (!_needsBackground && changed * 2 > background) || !HasNewStrokes(added);
    }

    /// <summary>A quick no for most places where the word is not.</summary>
    public bool CouldMatch(ScreenImage image, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (!IsInside(image, x, y))
        {
            return false;
        }

        var missed = 0;
        for (var probe = 0; probe < Probes; probe++)
        {
            var i = _strokes[(int)((long)probe * _strokes.Length / Probes)];
            missed += image[Area.Left + x + (i % Area.Width), Area.Top + y + (i / Area.Width)].DistanceTo(_colors[i]) <= Tolerance ? 0 : 1;
            if (missed > Probes / 6)
            {
                return false;
            }
        }

        return true;
    }

    private bool IsInside(ScreenImage image, int x, int y) =>
        Area.Left + x >= image.Left && Area.Top + y >= image.Top
        && Area.Right + x <= image.Left + image.Width && Area.Bottom + y <= image.Top + image.Height;

    /// <summary>The blinking text cursor does not count: a line as high as the word and thinner than any letter.</summary>
    private bool HasNewStrokes(ReadOnlySpan<int> added)
    {
        var (total, first, last) = (0, -1, -1);
        for (var column = 0; column < added.Length; column++)
        {
            if (added[column] > 0)
            {
                total += added[column];
                first = first < 0 ? column : first;
                last = column;
            }
        }

        var width = last - first + 1;
        var isCursor = width <= Math.Max(1, Area.Height / 12) && total >= width * Area.Height * 0.6;
        return total > StrayPixels && !isCursor;
    }
}
