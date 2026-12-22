using BoldingText.Core.Capture;

namespace BoldingText.Core.Layout;

/// <summary>
/// Finds the font size in pixels, and another font if the reported one is missing. Programs disagree on what a point
/// is (some ignore scaling or zoom), so the reported size counts only if the lines on screen are as long as they would
/// be in it.
/// </summary>
public static class FontMatcher
{
    private const double SizeTolerance = 0.04;
    private const double HeightTolerance = 0.2;

    /// <summary>Justified lines are longer than their text, but not higher.</summary>
    private const double MaximumStretch = 1.3;

    /// <summary>Less text than this says little about its size.</summary>
    private const int MinimumLetters = 3;

    /// <summary>
    /// Fonts that Windows and browsers use when the wanted one is missing or only described ("sans-serif").
    /// </summary>
    private static readonly string[] CommonFonts =
        ["Segoe UI", "Arial", "Times New Roman", "Consolas", "Courier New", "Calibri", "Verdana", "Georgia"];

    /// <returns>One font per run; null if none fits.</returns>
    public static IReadOnlyList<TextFont?> Match(
        IReadOnlyList<TextRun> runs, double scale, IPageMeasurer measurer)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(measurer);

        // All lines of one look together give a better estimate than each alone.
        var known = runs
            .Where(run => run.Look?.FontName is not null)
            .GroupBy(run => run.Look! with { Foreground = null, IsUnderlined = null })
            .ToDictionary(group => group.Key, group => Match(group.Key, [.. group], scale, measurer));
        return
        [
            .. runs.Select(run => run.Look?.FontName is null
                ? null
                : known[run.Look with { Foreground = null, IsUnderlined = null }]),
        ];
    }

    private static TextFont? Match(ReportedLook look, List<TextRun> runs, double scale, IPageMeasurer measurer)
    {
        // Tabs and lines without letters say nothing about the size.
        var samples = runs
            .Select(run => (Text: run.Text.Trim(), run.Bounds))
            .Where(sample => sample.Text.Count(char.IsLetter) >= MinimumLetters
                && !sample.Text.Any(char.IsControl))
            .OrderByDescending(sample => sample.Text.Length)
            .Take(12)
            .ToList();
        if (samples.Count == 0)
        {
            return null;
        }

        var sizes = look.FontPoints is > 0 and var points
            ? new[] { points * 96 / 72 * scale, points * 96 / 72 }
            : [];

        if (measurer.HasFont(look.FontName!))
        {
            var fitting = Fit(look.FontName!, mayDiffer: true);
            if (fitting is not null)
            {
                return fitting;
            }
        }

        // For another font, only the reported size may be used. Otherwise almost any font could be made to fit.
        return CommonFonts
            .Where(measurer.HasFont)
            .Select(name => Fit(name, mayDiffer: false))
            .FirstOrDefault(font => font is not null);

        TextFont? Fit(string name, bool mayDiffer)
        {
            const double reference = 100;
            var font = new TextFont(name, reference, look.Weight ?? 400, look.IsItalic == true);
            var measured = samples.Sum(sample => measurer.Measure(sample.Text, [], font).Advance);
            if (!(measured > 0))
            {
                return null;
            }

            var heights = samples.Select(sample => sample.Bounds.Height).Order().ToList();
            var byWidth = reference * samples.Sum(sample => sample.Bounds.Width) / measured;
            var byHeight = reference * heights[heights.Count / 2] / measurer.GetLineHeight(font);
            foreach (var size in sizes)
            {
                var stretch = byWidth / size;
                if (Math.Abs(stretch - 1) <= (mayDiffer ? SizeTolerance : SizeTolerance / 3)
                    || (mayDiffer && stretch is > 1 and <= MaximumStretch && Math.Abs((byHeight / size) - 1) <= HeightTolerance / 2))
                {
                    return font with { Size = size };
                }
            }

            return mayDiffer && Math.Abs((byWidth / byHeight) - 1) <= HeightTolerance
                ? font with { Size = byWidth }
                : null;
        }
    }
}
