using BoldingText.Core.Formatting;
using BoldingText.Core.Geometry;
using BoldingText.Core.Text;

namespace BoldingText.Core.Tracking;

/// <summary>
/// Finds out whether a program tells where its text is or where it was. Browsers tell the old places for some tenths of a
/// second after scrolling. The emphasised words have moved along by then, so they show it.
/// </summary>
public static class PlaceCheck
{
    /// <summary>Fewer words than this say too little.</summary>
    private const int MinimumWords = 5;

    /// <param name="lines">The lines with their places as the program tells them, relative to the window.</param>
    /// <param name="words">The emphasised words at their present places.</param>
    /// <returns>True if most of the words are not where the program says. False also if there is nothing to compare.</returns>
    public static bool IsOutdated(IReadOnlyList<(string Text, PixelRect Bounds)> lines, IReadOnlyList<ShownWord> words)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(words);
        var (known, right) = (0, 0);
        foreach (var word in words)
        {
            if (word.Drawing.Chunk is { } chunk)
            {
                known++;
                right += lines.Any(line => IsIn(line, chunk.Text, word.Area)) ? 1 : 0;
            }
        }

        return known >= MinimumWords && right * 2 < known;
    }

    /// <summary>
    /// How many words a line has if all of them are emphasised already, or 0. After scrolling this is so for most lines, and
    /// asking for their fonts again would take longer than everything about the new ones.
    /// </summary>
    /// <param name="text">The line.</param>
    /// <param name="bounds">Its place, relative to the window.</param>
    /// <param name="words">The emphasised words at their present places.</param>
    /// <param name="options">How they are emphasised.</param>
    public static int CountKnown(string text, PixelRect bounds, IReadOnlyList<ShownWord> words, EmphasisOptions options)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(words);
        var expected = TextChunks.Split(text, options).Where(chunk => chunk.Words.Count > 0)
            .GroupBy(chunk => chunk.Text).ToDictionary(group => group.Key, group => group.Count());
        var count = 0;
        foreach (var word in words)
        {
            if (word.Drawing.Chunk is { } chunk && IsIn((text, bounds), chunk.Text, word.Area)
                && expected.TryGetValue(chunk.Text, out var left) && left > 0)
            {
                expected[chunk.Text] = left - 1;
                count += word.Drawing.Words;
            }
        }

        return expected.Values.All(left => left == 0) ? count : 0;
    }

    private static bool IsIn((string Text, PixelRect Bounds) line, string text, PixelRect area)
    {
        var middle = area.Top + (area.Height / 2);
        return middle >= line.Bounds.Top && middle < line.Bounds.Bottom
            && area.Left < line.Bounds.Right && area.Right > line.Bounds.Left
            && line.Text.Contains(text, StringComparison.Ordinal);
    }
}
