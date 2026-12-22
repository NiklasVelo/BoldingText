using System.Buffers;
using System.Globalization;
using System.Text;

namespace BoldingText.Core.Formatting;

/// <summary>
/// Finds the words of a text and decides how much of each beginning is emphasised.
/// </summary>
/// <remarks>
/// <para>Counting and cutting happen on user-perceived characters, so a range never splits a surrogate pair
/// or separates a letter from its combining marks.</para>
/// <para>An apostrophe inside a word belongs to it ("don't"), a hyphen starts a new word ("E-Mail"), and a soft
/// hyphen is ignored. Words that start with a digit, web addresses and mail addresses are left alone. So are words
/// in scripts without upper and lower case (Arabic, Hebrew, Chinese, Thai and others): joined letters or missing
/// word spacing need rules of their own.</para>
/// </remarks>
public static class WordEmphasizer
{
    private const char SoftHyphen = '­';
    private const char EnclosingKeycap = '⃣';

    private static readonly SearchValues<char> Apostrophes = SearchValues.Create("'’ʼ");

    private enum CharacterKind
    {
        Other,
        Letter,
        UncasedLetter,
        Digit,
        Apostrophe,
        SoftHyphen,
    }

    public static IReadOnlyList<EmphasizedWord> Analyze(string text, EmphasisOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        options ??= EmphasisOptions.Default;

        var words = new List<EmphasizedWord>();
        var position = 0;
        while (position < text.Length)
        {
            if (char.IsWhiteSpace(text[position]))
            {
                position++;
                continue;
            }

            var end = position;
            while (end < text.Length && !char.IsWhiteSpace(text[end]))
            {
                end++;
            }

            var addressStart = FindAddress(text.AsSpan(position, end - position));
            AddWords(text, position, addressStart < 0 ? end : position + addressStart, options, words);
            position = end;
        }

        return words;
    }

    /// <summary>Start of a web or mail address in a chunk without white space, or -1.</summary>
    private static int FindAddress(ReadOnlySpan<char> chunk)
    {
        var scheme = chunk.IndexOf("://", StringComparison.Ordinal);
        if (scheme > 0)
        {
            var start = scheme;
            while (start > 0 && (char.IsAsciiLetterOrDigit(chunk[start - 1]) || chunk[start - 1] is '+' or '-' or '.'))
            {
                start--;
            }

            if (start < scheme)
            {
                return start;
            }
        }

        var www = chunk.IndexOf("www.", StringComparison.OrdinalIgnoreCase);
        if (www >= 0 && (www == 0 || !char.IsLetterOrDigit(chunk[www - 1])))
        {
            return www;
        }

        var at = chunk.IndexOf('@');
        if (at > 0 && chunk[(at + 1)..].IndexOf('.') > 0)
        {
            return 0;
        }

        return -1;
    }

    private static void AddWords(string text, int start, int end, EmphasisOptions options, List<EmphasizedWord> words)
    {
        // End position of every counted character of the current word.
        var ends = new List<int>();
        var wordStart = -1;
        var skipWord = false;

        var position = start;
        while (position < end)
        {
            var length = StringInfo.GetNextTextElementLength(text.AsSpan(position, end - position));
            var kind = Classify(text.AsSpan(position, length));

            switch (kind)
            {
                case CharacterKind.Letter or CharacterKind.UncasedLetter or CharacterKind.Digit:
                    if (wordStart < 0)
                    {
                        wordStart = position;
                        skipWord = kind == CharacterKind.Digit;
                    }

                    skipWord |= kind == CharacterKind.UncasedLetter;
                    ends.Add(position + length);
                    break;

                case CharacterKind.Apostrophe or CharacterKind.SoftHyphen:
                    // Part of the word only if the word goes on; a trailing one is cut off by using the last counted end.
                    break;

                default:
                    Flush();
                    break;
            }

            // An apostrophe joins letters only when it stands alone between them.
            if (kind == CharacterKind.Apostrophe
                && (position + length >= end || !StartsWithLetter(text.AsSpan(position + length, end - position - length))))
            {
                Flush();
            }

            position += length;
        }

        Flush();

        void Flush()
        {
            if (wordStart >= 0 && !skipWord)
            {
                var emphasized = options.CountFor(ends.Count);
                words.Add(new EmphasizedWord(wordStart, ends[^1] - wordStart, ends[emphasized - 1] - wordStart));
            }

            wordStart = -1;
            skipWord = false;
            ends.Clear();
        }
    }

    private static bool StartsWithLetter(ReadOnlySpan<char> text) =>
        Classify(text) is CharacterKind.Letter or CharacterKind.UncasedLetter;

    private static CharacterKind Classify(ReadOnlySpan<char> character)
    {
        if (Apostrophes.Contains(character[0]))
        {
            return CharacterKind.Apostrophe;
        }

        if (character[0] == SoftHyphen)
        {
            return CharacterKind.SoftHyphen;
        }

        if (Rune.DecodeFromUtf16(character, out var rune, out _) != OperationStatus.Done)
        {
            return CharacterKind.Other;
        }

        switch (Rune.GetUnicodeCategory(rune))
        {
            case UnicodeCategory.UppercaseLetter:
            case UnicodeCategory.LowercaseLetter:
            case UnicodeCategory.TitlecaseLetter:
            case UnicodeCategory.ModifierLetter:
                return CharacterKind.Letter;

            case UnicodeCategory.OtherLetter:
                return CharacterKind.UncasedLetter;

            case UnicodeCategory.DecimalDigitNumber:
            case UnicodeCategory.LetterNumber:
            case UnicodeCategory.OtherNumber:
                // A digit inside a key cap is an emoji.
                return character.Length > 1 && character[1..Math.Min(character.Length, 3)].Contains(EnclosingKeycap)
                    ? CharacterKind.Other
                    : CharacterKind.Digit;

            default:
                return CharacterKind.Other;
        }
    }
}
