using System.Globalization;
using System.Text;
using BoldingText.Core.Formatting;

namespace BoldingText.Core.Text;

/// <summary>A piece of text between white space, such as a word with its punctuation.</summary>
/// <param name="Text">The piece.</param>
/// <param name="Words">The words in it, as positions in <paramref name="Text"/>; can be empty.</param>
/// <param name="CanBeRedrawn">False if it holds characters that may look different when drawn again.</param>
public sealed record TextChunk(string Text, IReadOnlyList<EmphasizedWord> Words, bool CanBeRedrawn)
{
    /// <summary>Leaves out the text so that it cannot end up in a log or an error message.</summary>
    public override string ToString() => $"{nameof(TextChunk)} ({Text.Length} characters)";
}

public static class TextChunks
{
    public static IReadOnlyList<TextChunk> Split(string text, EmphasisOptions options)
    {
        ArgumentNullException.ThrowIfNull(text);
        var chunks = new List<TextChunk>();
        var position = 0;
        while (position < text.Length)
        {
            var start = position;
            while (position < text.Length && !char.IsWhiteSpace(text[position]))
            {
                position++;
            }

            if (position > start)
            {
                var chunk = text[start..position];
                chunks.Add(new TextChunk(chunk, WordEmphasizer.Analyze(chunk, options), CanBeRedrawn(chunk)));
            }

            position++;
        }

        return chunks;
    }

    /// <summary>
    /// Emoji come in colour, scripts without cases may be joined or run from right to left, and invisible characters
    /// may or may not take up space.
    /// </summary>
    private static bool CanBeRedrawn(string chunk)
    {
        foreach (var rune in chunk.EnumerateRunes())
        {
            switch (Rune.GetUnicodeCategory(rune))
            {
                case UnicodeCategory.OtherLetter:
                case UnicodeCategory.OtherSymbol:
                case UnicodeCategory.Control:
                case UnicodeCategory.Format:
                case UnicodeCategory.PrivateUse:
                case UnicodeCategory.Surrogate:
                case UnicodeCategory.OtherNotAssigned:
                    return false;
            }
        }

        return true;
    }
}
