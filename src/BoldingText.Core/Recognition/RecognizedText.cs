using BoldingText.Core.Geometry;

namespace BoldingText.Core.Recognition;

/// <summary>A word as text recognition found it. The letters can be wrong, so they are never drawn.</summary>
public sealed record RecognizedWord(string Text, PixelRect Bounds)
{
    /// <summary>Leaves out the text so that it cannot end up in a log or an error message.</summary>
    public override string ToString() => $"{nameof(RecognizedWord)} ({Text.Length} characters)";
}

/// <summary>Words that stand next to each other, from left to right.</summary>
public sealed record RecognizedLine(IReadOnlyList<RecognizedWord> Words)
{
    public PixelRect Bounds
    {
        get
        {
            var (left, top) = (Words.Min(word => word.Bounds.Left), Words.Min(word => word.Bounds.Top));
            return new PixelRect(
                left, top, Words.Max(word => word.Bounds.Right) - left, Words.Max(word => word.Bounds.Bottom) - top);
        }
    }

    public override string ToString() => $"{nameof(RecognizedLine)} ({Words.Count} words)";

    /// <summary>
    /// Puts words into lines by their place. Text recognition does that too, but it joins columns that stand side by
    /// side, and words have been left out since.
    /// </summary>
    public static IReadOnlyList<RecognizedLine> Group(IEnumerable<RecognizedWord> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        var rows = new List<List<RecognizedWord>>();
        foreach (var word in words.Where(word => !word.Bounds.IsEmpty).OrderBy(word => word.Bounds.Left))
        {
            // The nearest row that ends to the left of the word, at the same height and not too far away.
            var row = rows
                .Where(row => IsNext(row[^1].Bounds, word.Bounds))
                .MaxBy(row => row[^1].Bounds.Right);
            if (row is null)
            {
                rows.Add([word]);
            }
            else
            {
                row.Add(word);
            }
        }

        return [.. rows.Select(row => new RecognizedLine(row)).OrderBy(line => line.Bounds.Top).ThenBy(line => line.Bounds.Left)];
    }

    private static bool IsNext(PixelRect before, PixelRect word)
    {
        var shared = Math.Min(before.Bottom, word.Bottom) - Math.Max(before.Top, word.Top);
        var height = Math.Max(before.Height, word.Height);
        return shared >= Math.Min(before.Height, word.Height) / 2
            && word.Left >= before.Right - (height / 4)
            && word.Left - before.Right <= height * 2;
    }
}
