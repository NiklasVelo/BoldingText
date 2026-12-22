using BoldingText.Core.Formatting;
using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;
using BoldingText.Core.Layout;

namespace BoldingText.Core.Recognition;

/// <param name="Lines">The lines with emphasised words, to watch them for changes.</param>
/// <param name="Patches">The emphasised letters.</param>
/// <param name="Report">How many words were emphasised and why others were not.</param>
public sealed record RecognizedScene(
    IReadOnlyList<PixelRect> Lines, IReadOnlyList<PixelPatch> Patches, LayoutReport Report)
{
    public override string ToString() => $"{nameof(RecognizedScene)} ({Patches.Count} patches)";
}

/// <summary>Emphasises recognised words in a picture of the screen. Whatever is not certain keeps its original look.</summary>
public static class RecognizedLayout
{
    /// <summary>A pixel belongs to a letter from this share of the contrast between text and background.</summary>
    private const double InkThreshold = 0.3;

    private const double MinimumBackgroundShare = 0.35;

    /// <summary>Lower text has too few pixels to tell its letters apart.</summary>
    private const double MinimumHeight = 5;

    /// <param name="words">The recognised words, in screen pixels.</param>
    /// <param name="image">The screen without the overlay.</param>
    /// <param name="map">What may be read.</param>
    /// <param name="covered">Areas covered by other windows.</param>
    /// <param name="options">How much to emphasise.</param>
    /// <param name="weight">How bold.</param>
    public static RecognizedScene Arrange(
        IEnumerable<RecognizedWord> words,
        ScreenImage image,
        SurfaceMap map,
        IReadOnlyList<PixelRect> covered,
        EmphasisOptions options,
        int weight)
    {
        ArgumentNullException.ThrowIfNull(words);
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(covered);
        var report = new LayoutReport();

        // Once more after erasing: a word may have been guessed from what was left at an edge.
        var allowed = words.Where(word => map.Allows(word.Bounds)).ToList();
        var lines = new List<PixelRect>();
        var patches = new List<PixelPatch>();
        foreach (var line in RecognizedLine.Group(allowed))
        {
            var width = LetterThickener.GetWidth(line.Words.Max(word => word.Bounds.Height), weight);
            var before = patches.Count;
            foreach (var word in line.Words)
            {
                var found = WordEmphasizer.Analyze(word.Text, options);
                if (found.Count == 0)
                {
                    continue;
                }

                if (Emphasize(word, found, image, covered, width, out var reason) is { } drawn)
                {
                    patches.AddRange(drawn);
                    report.AddShown(found.Count);
                }
                else
                {
                    report.Skip(reason, found.Count);
                }
            }

            if (patches.Count > before)
            {
                lines.Add(line.Bounds);
            }
        }

        return new RecognizedScene(lines, patches, report);
    }

    private static List<PixelPatch>? Emphasize(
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
        if (TextColors.FindBackground(image, area, MinimumBackgroundShare) is not { } background)
        {
            return null;
        }

        var contrast = TextColors.FindStrongest(image, area, background).DistanceTo(background);
        if (contrast < TextColors.MinimumContrast)
        {
            return null;
        }

        var limit = Math.Max(1, (int)(contrast * InkThreshold));
        if (FitToInk(area) is not { } exact)
        {
            reason = SkipReason.Place;
            return null;
        }

        var letters = new LetterPlaces(word.Text, exact, IsInk);
        var patches = new List<PixelPatch>();
        foreach (var entry in found)
        {
            var (left, right) = letters.Find(entry.Start, entry.Start + entry.EmphasisLength);
            if (right > left)
            {
                patches.Add(LetterThickener.Thicken(
                    image, exact with { Left = left, Right = right }, background, width));
            }
        }

        if (patches.Exists(patch => covered.Any(other => !other.Intersect(patch.Area).IsEmpty)))
        {
            reason = SkipReason.Covered;
            return null;
        }

        return patches;

        bool IsInk(int x, int y) => image[x, y].DistanceTo(background) >= limit;

        // Recognised places are a little too large or too small. The word has to end in empty columns on both sides.
        PixelArea? FitToInk(PixelArea rough)
        {
            var reach = Math.Max(2, rough.Height / 4);
            var (left, right) = (rough.Left, rough.Right - 1);
            while (left <= right && !HasInk(left, rough.Top, rough.Bottom))
            {
                left++;
            }

            while (right > left && !HasInk(right, rough.Top, rough.Bottom))
            {
                right--;
            }

            if (left > right)
            {
                return null;
            }

            for (var i = 0; HasInk(left - 1, rough.Top, rough.Bottom); i++, left--)
            {
                if (i == reach)
                {
                    return null;
                }
            }

            for (var i = 0; HasInk(right + 1, rough.Top, rough.Bottom); i++, right++)
            {
                if (i == reach)
                {
                    return null;
                }
            }

            // Rows are only added: accents and descenders can lie outside.
            var (top, bottom) = (rough.Top, rough.Bottom);
            for (var i = 0; i < reach && RowHasInk(top - 1, left, right); i++)
            {
                top--;
            }

            for (var i = 0; i < reach && RowHasInk(bottom, left, right); i++)
            {
                bottom++;
            }

            return new PixelArea(left, top, right + 1, bottom);
        }

        bool HasInk(int x, int top, int bottom)
        {
            for (var y = top; y < bottom && x >= image.Left && x < image.Left + image.Width; y++)
            {
                if (IsInk(x, y))
                {
                    return true;
                }
            }

            return false;
        }

        bool RowHasInk(int y, int left, int right)
        {
            for (var x = left; x <= right && y >= image.Top && y < image.Top + image.Height; x++)
            {
                if (IsInk(x, y))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
