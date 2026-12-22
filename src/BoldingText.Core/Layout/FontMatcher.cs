using System.Globalization;
using System.Text;
using BoldingText.Core.Capture;
using BoldingText.Core.Geometry;

namespace BoldingText.Core.Layout;

/// <param name="Fonts">One font per run; null if none fits.</param>
/// <param name="Reports">One line per look: what the program says, what was measured and what came out. Holds no text.</param>
public sealed record FontMatches(IReadOnlyList<TextFont?> Fonts, IReadOnlyList<string> Reports);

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

    public static FontMatches Match(IReadOnlyList<TextRun> runs, double scale, IPageMeasurer measurer)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(measurer);

        // All lines of one look together give a better estimate than each alone.
        var known = new Dictionary<ReportedLook, TextFont?>();
        var reports = new List<string>();
        foreach (var group in runs
            .Where(run => run.Look?.FontName is not null)
            .GroupBy(run => run.Look! with { Foreground = null, IsUnderlined = null }))
        {
            var (font, report) = Match(group.Key, [.. group], scale, measurer);
            known[group.Key] = font;
            reports.Add(report);
        }

        return new FontMatches(
            [
                .. runs.Select(run => run.Look?.FontName is null
                    ? null
                    : known[run.Look with { Foreground = null, IsUnderlined = null }]),
            ],
            reports);
    }

    private static (TextFont? Font, string Report) Match(
        ReportedLook look, List<TextRun> runs, double scale, IPageMeasurer measurer)
    {
        var report = new StringBuilder();
        report.Append(CultureInfo.InvariantCulture, $"{look.FontName}, {look.FontPoints} pt, weight {look.Weight}, italic {look.IsItalic}; {runs.Count} lines: ");

        // Tabs and lines without letters say nothing about the size.
        var samples = runs
            .Select(run => new Sample(run.Text.TrimEnd(), run.Bounds))
            .Where(sample => sample.Text.Count(char.IsLetter) >= MinimumLetters
                && !sample.Text.Any(char.IsControl))
            .OrderByDescending(sample => sample.Text.Length)
            .Take(12)
            .ToList();
        if (samples.Count == 0)
        {
            return (null, report.Append("rejected, no line with enough letters").ToString());
        }

        var sizes = look.FontPoints is > 0 and var points
            ? new[] { points * 96 / 72 * scale, points * 96 / 72 }
            : [];

        if (!measurer.HasFont(look.FontName!))
        {
            report.Append("not installed; ");
        }
        else if (Fit(look.FontName!, isReported: true) is { } fitting)
        {
            return (fitting, report.ToString());
        }

        // For another font, only the reported size may be used. Otherwise almost any font could be made to fit.
        foreach (var name in CommonFonts.Where(name => name != look.FontName && measurer.HasFont(name)))
        {
            if (Fit(name, isReported: false) is { } other)
            {
                return (other, report.ToString());
            }
        }

        return (null, report.Append("rejected").ToString());

        TextFont? Fit(string name, bool isReported)
        {
            const double reference = 100;
            var font = new TextFont(name, reference, look.Weight ?? 400, look.IsItalic == true);

            // Each line on its own: a program can report the text of a whole paragraph with the place of its only
            // visible line. Added up, one such line would spoil the estimate for all.
            var byWidth = samples
                .Select(sample => (Sample: sample, Size: reference * sample.Bounds.Width / measurer.Measure(sample.Text, [], font).Advance))
                .Where(entry => double.IsFinite(entry.Size))
                .OrderBy(entry => entry.Size)
                .ToList();
            if (byWidth.Count == 0)
            {
                return null;
            }

            var width = byWidth[byWidth.Count / 2].Size;
            var heights = samples.Select(sample => sample.Bounds.Height).Order().ToList();
            var height = reference * heights[heights.Count / 2] / measurer.GetLineHeight(font);
            var tolerance = isReported ? SizeTolerance : SizeTolerance / 3;

            TextFont? result = null;
            foreach (var size in sizes)
            {
                var fitting = byWidth.Count(entry => Math.Abs((entry.Size / size) - 1) <= tolerance);
                var stretch = width / size;
                if (fitting * 2 >= byWidth.Count
                    || (isReported && stretch is > 1 and <= MaximumStretch && Math.Abs((height / size) - 1) <= HeightTolerance / 2))
                {
                    result = font with { Size = size };
                    break;
                }
            }

            result ??= isReported && Math.Abs((width / height) - 1) <= HeightTolerance ? font with { Size = width } : null;
            if (isReported || result is not null)
            {
                var (shortest, longest) = (byWidth[0], byWidth[^1]);
                report.Append(CultureInfo.InvariantCulture, $"{name} by width {width:0.0} px (of {byWidth.Count} lines, {shortest.Size:0.0} to {longest.Size:0.0}), ");
                report.Append(CultureInfo.InvariantCulture, $"by height {height:0.0} px, limits {tolerance:P1} of the reported size or {HeightTolerance:P0} between both; ");
                report.Append(CultureInfo.InvariantCulture, $"smallest from {shortest.Sample.Text.Length} characters on {shortest.Sample.Bounds.Width:0} x {shortest.Sample.Bounds.Height:0} px; ");
                report.Append(result is null
                    ? "does not fit; "
                    : string.Create(CultureInfo.InvariantCulture, $"used with {result.Size:0.00} px"));
            }

            return result;
        }
    }

    private readonly record struct Sample(string Text, PixelRect Bounds)
    {
        public override string ToString() => $"{nameof(Sample)} ({Text.Length} characters)";
    }
}
