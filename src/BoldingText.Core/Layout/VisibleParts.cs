using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;
using BoldingText.Core.Text;

namespace BoldingText.Core.Layout;

/// <summary>The parts of a line that no other window covers, and which words stand there.</summary>
public static class VisibleParts
{
    /// <summary>
    /// The parts of a line that can be seen in full height, from left to right. A column of which only a pixel is covered
    /// counts as covered: a letter cut off there cannot be recognised.
    /// </summary>
    public static IReadOnlyList<PixelArea> Find(PixelArea line, IReadOnlyList<PixelRect> covered)
    {
        ArgumentNullException.ThrowIfNull(covered);
        var parts = new List<PixelArea>();
        if (line.IsEmpty)
        {
            return parts;
        }

        var left = line.Left;
        foreach (var area in covered
            .Where(area => area.Top < line.Bottom && area.Bottom > line.Top && area.Left < line.Right && area.Right > line.Left)
            .OrderBy(area => area.Left))
        {
            var end = (int)Math.Floor(area.Left);
            if (end > left)
            {
                parts.Add(line with { Left = left, Right = end });
            }

            left = Math.Max(left, (int)Math.Ceiling(area.Right));
        }

        if (left < line.Right)
        {
            parts.Add(line with { Left = left });
        }

        return parts;
    }

    /// <summary>
    /// Where the letters of each chunk should begin and end. Usually one word leads to the next, but not across a gap in
    /// what can be seen.
    /// </summary>
    /// <returns>Null if the line is not about as long as its text would be.</returns>
    public static IReadOnlyList<(double Left, double Right)>? Estimate(
        string text, PixelRect line, IReadOnlyList<TextChunk> chunks, TextFont font, IPageMeasurer measurer)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(chunks);
        ArgumentNullException.ThrowIfNull(measurer);
        var all = text.TrimEnd();
        var advance = measurer.Measure(all, [], font).Advance;
        if (!(advance > 0) || line.Width / advance is < 0.9 or > 1.3)
        {
            return null;
        }

        // Justified lines get their length from wider spaces; differences in rounding are spread over all letters.
        var spaces = all.Count(char.IsWhiteSpace);
        var extra = line.Width > advance && spaces > 0 ? (line.Width - advance) / spaces : 0;
        var scale = extra > 0 ? 1 : line.Width / advance;

        var places = new List<(double, double)>(chunks.Count);
        var position = 0;
        foreach (var chunk in chunks)
        {
            position = all.IndexOf(chunk.Text, position, StringComparison.Ordinal);
            var before = all[..position];
            var start = line.Left
                + (measurer.Measure(before, [], font).Advance * scale)
                + (before.Count(char.IsWhiteSpace) * extra);
            var metrics = measurer.Measure(chunk.Text, [], font);
            places.Add((start + (metrics.InkLeft * scale), start + (metrics.InkRight * scale)));
            position += chunk.Text.Length;
        }

        return places;
    }
}
