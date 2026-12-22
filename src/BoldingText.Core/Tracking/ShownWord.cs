using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;
using BoldingText.Core.Layout;
using BoldingText.Core.Recognition;

namespace BoldingText.Core.Tracking;

/// <summary>What is drawn for one word, at the place where it was read. Never changes; the word only moves.</summary>
/// <param name="Area">The place of the word, relative to its window.</param>
/// <param name="Chunk">The word drawn anew, if the program shares its text.</param>
/// <param name="Patches">Otherwise the strokes added to its letters.</param>
public sealed record WordDrawing(PixelRect Area, PlacedChunk? Chunk, IReadOnlyList<PixelPatch> Patches)
{
    /// <summary>How many words are emphasised in it; "E-Mail-Adresse" has three.</summary>
    public int Words => Chunk?.Words.Count ?? Patches.Count;

    public override string ToString() => $"{nameof(WordDrawing)} ({Area.Width} x {Area.Height})";
}

/// <summary>An emphasised word: what is drawn, how to recognise the original, and how far it has moved since.</summary>
/// <param name="Drawing">The same object as long as the emphasis stays the same.</param>
/// <param name="Print">The original.</param>
/// <param name="X">Pixels to the right since it was read.</param>
/// <param name="Y">Pixels down since it was read.</param>
public sealed record ShownWord(WordDrawing Drawing, WordPrint Print, int X = 0, int Y = 0)
{
    /// <summary>Where the word is now.</summary>
    public PixelRect Area => Drawing.Area.Offset(X, Y);

    /// <summary>The pixels that are compared, now.</summary>
    public PixelArea Zone => new(Print.Area.Left + X, Print.Area.Top + Y, Print.Area.Right + X, Print.Area.Bottom + Y);

    /// <summary>Whether the text came from the program and not from text recognition.</summary>
    public bool IsExact => Drawing.Chunk is not null;

    public override string ToString() => $"{nameof(ShownWord)} ({Area})";

    /// <summary>The words of a page, ready to be followed.</summary>
    /// <param name="chunks">The words with their places in the picture.</param>
    /// <param name="image">The picture they were found in.</param>
    public static IReadOnlyList<ShownWord> From(IEnumerable<PlacedChunk> chunks, ScreenImage image)
    {
        ArgumentNullException.ThrowIfNull(chunks);
        return
        [
            .. from chunk in chunks
               let print = WordPrint.Take(image, chunk.Mask, chunk.Foreground, chunk.Background, needsBackground: true)
               where print is not null
               select new ShownWord(new WordDrawing(chunk.Mask, chunk, []), print),
        ];
    }
}
