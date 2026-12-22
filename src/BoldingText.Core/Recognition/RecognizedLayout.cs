using BoldingText.Core.Formatting;
using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;
using BoldingText.Core.Layout;
using BoldingText.Core.Tracking;

namespace BoldingText.Core.Recognition;

/// <param name="Words">The emphasised words, ready to be followed.</param>
/// <param name="Report">How many words were emphasised and why others were not.</param>
public sealed record RecognizedScene(IReadOnlyList<ShownWord> Words, LayoutReport Report)
{
    public override string ToString() => $"{nameof(RecognizedScene)} ({Words.Count} words)";
}

/// <summary>Emphasises recognised words in a picture of the screen. Whatever is not certain keeps its original look.</summary>
public static class RecognizedLayout
{
    private const double MinimumBackgroundShare = 0.35;

    /// <summary>Lower text has too few pixels to tell its letters apart.</summary>
    private const double MinimumHeight = 5;

    /// <summary>Lines with fewer letters are mostly symbols that look like a letter.</summary>
    private const int MinimumLetters = 3;

    /// <param name="words">The recognised words, in the places of the picture.</param>
    /// <param name="image">The screen without the overlay.</param>
    /// <param name="covered">Areas covered by other windows.</param>
    /// <param name="options">How much to emphasise.</param>
    /// <param name="weight">How bold.</param>
    public static RecognizedScene Arrange(
        IEnumerable<RecognizedWord> words,
        ScreenImage image,
        IReadOnlyList<PixelRect> covered,
        EmphasisOptions options,
        int weight)
    {
        ArgumentNullException.ThrowIfNull(words);
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(covered);
        var report = new LayoutReport();
        var shown = new List<ShownWord>();
        foreach (var line in RecognizedLine.Group(words))
        {
            if (line.Words.Sum(word => word.Text.Count(char.IsLetter)) < MinimumLetters)
            {
                continue;
            }

            var width = LetterThickener.GetWidth(line.Words.Max(word => word.Bounds.Height), weight);
            foreach (var word in line.Words)
            {
                var found = WordEmphasizer.Analyze(word.Text, options);
                if (found.Count == 0)
                {
                    continue;
                }

                if (Emphasize(word, found, image, covered, width, out var reason) is { } drawn)
                {
                    shown.Add(drawn);
                    report.AddShown(found.Count);
                }
                else
                {
                    report.Skip(reason, found.Count);
                }
            }
        }

        return new RecognizedScene(shown, report);
    }

    private static ShownWord? Emphasize(
        RecognizedWord word,
        IReadOnlyList<EmphasizedWord> found,
        ScreenImage image,
        IReadOnlyList<PixelRect> covered,
        double width,
        out SkipReason reason)
    {
        // Cut off at the edge of the picture, or perhaps the visible end of a word below another window.
        if (!image.Bounds.Grow(-1).Contains(word.Bounds))
        {
            reason = SkipReason.Cut;
            return null;
        }

        if (covered.Any(area => !area.Grow(2).Intersect(word.Bounds).IsEmpty))
        {
            reason = SkipReason.Covered;
            return null;
        }

        var area = PixelArea.Around(word.Bounds, image);
        if (area.Height < MinimumHeight)
        {
            reason = SkipReason.Place;
            return null;
        }

        reason = SkipReason.Color;
        foreach (var ink in FindInks(image, area))
        {
            reason = SkipReason.Place;
            if (FitToInk(image, area, ink) is not { } exact || exact.Height < area.Height / 2)
            {
                continue;
            }

            var letters = new LetterPlaces(word.Text, exact, (x, y) => ink.Contains(image[x, y]));
            var patches = new List<PixelPatch>();
            foreach (var entry in found)
            {
                var (left, right) = letters.Find(entry.Start, entry.Start + entry.EmphasisLength);
                if (right > left)
                {
                    patches.Add(LetterThickener.Thicken(image, exact with { Left = left, Right = right }, ink, width));
                }
            }

            if (patches.Exists(patch => covered.Any(other => !other.Intersect(patch.Area).IsEmpty)))
            {
                reason = SkipReason.Covered;
                return null;
            }

            var place = new PixelRect(exact.Left, exact.Top, exact.Width, exact.Height);
            if (WordPrint.Take(image, place, ink.Text, ink.Background, needsBackground: false) is { } print)
            {
                return new ShownWord(new WordDrawing(place, null, patches), print);
            }
        }

        return null;
    }

    /// <summary>What the letters could be told by: a single colour behind them, or else their own colour.</summary>
    private static IEnumerable<LetterInk> FindInks(ScreenImage image, PixelArea area)
    {
        // With a little around the word: heavy letters can fill more than half of their own place.
        var around = PixelArea.Around(
            new PixelRect(area.Left, area.Top, area.Width, area.Height).Grow(Math.Max(2, area.Height / 4)), image);
        if (TextColors.FindBackground(image, around, MinimumBackgroundShare) is { } background)
        {
            var strongest = TextColors.FindStrongest(image, area, background);
            if (strongest.DistanceTo(background) >= TextColors.MinimumContrast)
            {
                yield return new LetterInk(strongest, background);
            }
        }

        // Bold text on a picture can itself be the most frequent colour, so this is tried as well.
        foreach (var text in TextColors.FindOnPicture(image, area))
        {
            yield return new LetterInk(text, null);
        }
    }

    /// <summary>
    /// Recognised places are a little too large or too small. The word has to end in empty columns on both sides.
    /// </summary>
    private static PixelArea? FitToInk(ScreenImage image, PixelArea rough, LetterInk ink)
    {
        var reach = Math.Max(2, rough.Height / 4);
        var (left, right) = (rough.Left, rough.Right - 1);
        while (left <= right && !HasInk(left))
        {
            left++;
        }

        while (right > left && !HasInk(right))
        {
            right--;
        }

        if (left > right)
        {
            return null;
        }

        for (var i = 0; HasInk(left - 1); i++, left--)
        {
            if (i == reach)
            {
                return null;
            }
        }

        for (var i = 0; HasInk(right + 1); i++, right++)
        {
            if (i == reach)
            {
                return null;
            }
        }

        // Rows are only added: accents and descenders can lie outside.
        var (top, bottom) = (rough.Top, rough.Bottom);
        for (var i = 0; i < reach && RowHasInk(top - 1); i++)
        {
            top--;
        }

        for (var i = 0; i < reach && RowHasInk(bottom); i++)
        {
            bottom++;
        }

        return new PixelArea(left, top, right + 1, bottom);

        bool HasInk(int x)
        {
            for (var y = rough.Top; y < rough.Bottom && x >= image.Left && x < image.Left + image.Width; y++)
            {
                if (ink.Contains(image[x, y]))
                {
                    return true;
                }
            }

            return false;
        }

        bool RowHasInk(int y)
        {
            for (var x = left; x <= right && y >= image.Top && y < image.Top + image.Height; x++)
            {
                if (ink.Contains(image[x, y]))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
