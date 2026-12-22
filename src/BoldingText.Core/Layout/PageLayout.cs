using System.Globalization;
using BoldingText.Core.Capture;
using BoldingText.Core.Formatting;
using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;
using BoldingText.Core.Recognition;
using BoldingText.Core.Text;

namespace BoldingText.Core.Layout;

/// <summary>A font as the overlay draws it. The size is in physical pixels.</summary>
public sealed record TextFont(string Name, double Size, int Weight, bool IsItalic);

/// <summary>Measures of a drawn text in pixels, relative to the start of its baseline; down is positive.</summary>
/// <param name="Advance">Distance to where the next character would start.</param>
/// <param name="InkLeft">Leftmost drawn pixel.</param>
/// <param name="InkRight">Rightmost drawn pixel.</param>
/// <param name="InkTop">Topmost drawn pixel, usually negative.</param>
/// <param name="InkBottom">Lowest drawn pixel.</param>
public readonly record struct TextMetrics(
    double Advance, double InkLeft, double InkRight, double InkTop, double InkBottom)
{
    public double InkWidth => InkRight - InkLeft;

    public double InkHeight => InkBottom - InkTop;
}

public interface IPageMeasurer
{
    /// <summary>Whether the font is installed. If not, drawing would silently use another one.</summary>
    bool HasFont(string name);

    double GetLineHeight(TextFont font);

    /// <param name="text">The text.</param>
    /// <param name="words">Words with an emphasised beginning; empty for the plain text.</param>
    /// <param name="font">The font of the plain text.</param>
    TextMetrics Measure(string text, IReadOnlyList<EmphasizedWord> words, TextFont font);
}

/// <summary>A piece of text to draw, in physical screen pixels.</summary>
/// <param name="Text">The text.</param>
/// <param name="Words">The words with their emphasised beginnings.</param>
/// <param name="Mask">Area to fill with the background colour first; it hides the original.</param>
/// <param name="Left">Start of the text.</param>
/// <param name="Baseline">Vertical position of the baseline, a whole pixel.</param>
/// <param name="HorizontalScale">At most 1; narrows the text so that it fits the original width.</param>
/// <param name="Font">The font of the original.</param>
/// <param name="Foreground">Text colour.</param>
/// <param name="Background">Background colour.</param>
public sealed record PlacedChunk(
    string Text,
    IReadOnlyList<EmphasizedWord> Words,
    PixelRect Mask,
    double Left,
    double Baseline,
    double HorizontalScale,
    TextFont Font,
    Rgb Foreground,
    Rgb Background)
{
    /// <summary>Leaves out the text so that it cannot end up in a log or an error message.</summary>
    public override string ToString() => $"{nameof(PlacedChunk)} ({Text.Length} characters)";
}

/// <summary>Why words keep their original look.</summary>
public enum SkipReason
{
    /// <summary>The program does not say how the text looks, or it is underlined.</summary>
    Look,

    /// <summary>The text is bold already.</summary>
    Bold,

    /// <summary>The font is not installed, or its size does not fit the text on screen.</summary>
    Font,

    /// <summary>The background is not one colour, or the text colour is not certain.</summary>
    Color,

    /// <summary>The word was not found where it should be on screen.</summary>
    Place,

    /// <summary>The word would have to be squeezed too much, even with the shortest emphasis.</summary>
    Narrow,

    /// <summary>The word holds characters that may look different when drawn again.</summary>
    Characters,

    /// <summary>Another window covers the word.</summary>
    Covered,

    /// <summary>The line is cut off at the edge of the page; nobody can read it there. Does not count.</summary>
    Cut,

    /// <summary>The word lies outside the area the user has chosen. Does not count.</summary>
    Outside,
}

/// <summary>How many words were emphasised and why others were not. Holds no text.</summary>
public sealed class LayoutReport
{
    private const int MaximumProblems = 15;
    private readonly List<string> _problems = [];
    private readonly int[] _skipped = new int[Enum.GetValues<SkipReason>().Length];

    public int Shown { get; private set; }

    /// <summary>Where the first word is that was not found on screen; null if there is none. Holds no text.</summary>
    public string? FirstMissed { get; internal set; }

    /// <summary>All words that can be read on screen, in the chosen area if there is one.</summary>
    public int Total => Shown + _skipped.Sum() - this[SkipReason.Cut] - this[SkipReason.Outside];

    /// <summary>What was found in lines with words that were not emphasised. Holds no text.</summary>
    public IReadOnlyList<string> Problems => _problems;

    /// <summary>How the font of each look was chosen or why it was rejected. Holds no text.</summary>
    public IReadOnlyList<string> Fonts { get; init; } = [];

    /// <summary>Whether so much was not found on screen that the picture was probably taken too early.</summary>
    public bool LooksUnfinished
    {
        get
        {
            var failed = this[SkipReason.Place] + this[SkipReason.Color] + this[SkipReason.Font];
            return failed > 3 && failed * 5 > Total * 2;
        }
    }

    public int this[SkipReason reason] => _skipped[(int)reason];

    public override string ToString() => string.Join(
        ", ",
        Enum.GetValues<SkipReason>().Where(reason => this[reason] > 0).Select(reason => $"{reason}: {this[reason]}"));

    /// <summary>Takes a snapshot, so that the words skipped in one line can be told from the others.</summary>
    internal int[] CountSkipped() => [.. _skipped];

    internal void AddProblem(int[] before, Func<string> describe)
    {
        var reasons = Enum.GetValues<SkipReason>()
            .Where(reason => this[reason] > before[(int)reason])
            .Select(reason => $"{reason} {this[reason] - before[(int)reason]}")
            .ToList();
        if (reasons.Count > 0 && _problems.Count < MaximumProblems)
        {
            _problems.Add($"{string.Join(", ", reasons)}: {describe()}");
        }
    }

    internal void AddShown(int words) => Shown += words;

    internal void Skip(SkipReason reason, int words) => _skipped[(int)reason] += words;
}

public sealed record PageScene(PixelRect Bounds, IReadOnlyList<PlacedChunk> Chunks, LayoutReport Report)
{
    /// <summary>Letters that are made bolder without drawing them anew, as used after text recognition.</summary>
    public IReadOnlyList<PixelPatch> Patches { get; init; } = [];

    public override string ToString() => $"{nameof(PageScene)} ({Chunks.Count} chunks, {Patches.Count} patches)";

    /// <summary>
    /// How the first words are drawn, relative to the page, so that two captures can be compared. Holds no text.
    /// </summary>
    public string DescribeStart() => string.Join(" | ", Chunks.Take(3).Select(chunk => string.Create(
        CultureInfo.InvariantCulture,
        $"left {chunk.Left - Bounds.Left:0.00} baseline {chunk.Baseline - Bounds.Top:0} narrowed {chunk.HorizontalScale:0.000} size {chunk.Font.Size:0.00} on {chunk.Background}")));
}

/// <summary>
/// Finds the words of a page in a picture of the screen and places their emphasised versions on top.
/// </summary>
/// <remarks>
/// The program tells only what stands in a line and roughly where. Each word is then looked for in the picture: it has
/// to begin and end where the font says, be as high as expected, and have gaps on both sides. This saves several
/// requests per word, and it proves that font, size and place are right. Whatever does not fit stays as it is.
/// </remarks>
public static class PageLayout
{
    /// <summary>Text of this weight or more is bold already; emphasis would not be visible.</summary>
    public const int BoldWeight = 600;

    /// <summary>A pixel belongs to a letter from this share of the contrast between text and background.</summary>
    private const double InkThreshold = 0.3;

    /// <summary>Lines may be a little higher or longer than a program says.</summary>
    private const double SideMargin = 2;

    /// <param name="content">The text and what is known about it.</param>
    /// <param name="image">The screen without the overlay.</param>
    /// <param name="coveredAreas">Areas covered by other windows.</param>
    /// <param name="caret">
    /// The blinking text cursor, or an empty rectangle. It is as high as the line and touches the word behind it, which
    /// would look too high.
    /// </param>
    /// <param name="scale">Scale of the monitor the text is drawn for.</param>
    /// <param name="options">How much to emphasise.</param>
    /// <param name="measurer">Measures with the fonts of the overlay.</param>
    /// <param name="region">The area the user has chosen; null for everything.</param>
    public static PageScene Arrange(
        PageContent content,
        ScreenImage image,
        IReadOnlyList<PixelRect> coveredAreas,
        PixelRect caret,
        double scale,
        EmphasisOptions options,
        IPageMeasurer measurer,
        PixelRect? region = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(coveredAreas);
        ArgumentNullException.ThrowIfNull(measurer);

        // Lines next to a password field were not even read; this keeps its pixels out as well.
        foreach (var area in content.ProtectedAreas)
        {
            image.Blank(area);
        }

        var (fonts, fontReports) = FontMatcher.Match(content.Runs, scale, measurer);
        var report = new LayoutReport { Fonts = fontReports };
        var placed = new List<PlacedChunk>();
        for (var i = 0; i < content.Runs.Count; i++)
        {
            var run = content.Runs[i];
            var chunks = TextChunks.Split(run.Text, options);
            var words = chunks.Sum(chunk => chunk.Words.Count);
            if (words == 0)
            {
                continue;
            }

            if (region?.Intersect(run.Bounds).IsEmpty == true)
            {
                report.Skip(SkipReason.Outside, words);
            }
            else if (run.Look is not { IsUnderlined: not true, FontName: not null } look)
            {
                report.Skip(SkipReason.Look, words);
            }
            else if (look.Weight >= BoldWeight)
            {
                report.Skip(SkipReason.Bold, words);
            }
            else if (fonts[i] is not { } font)
            {
                report.Skip(SkipReason.Font, words);
            }
            else if (IsCut(run.Bounds, content.State.Bounds, measurer.GetLineHeight(font)))
            {
                report.Skip(SkipReason.Cut, words);
            }
            else
            {
                var area = FindArea(content.Runs, i, font, image, measurer);
                var target = new Target(content.State.Bounds, coveredAreas, region, placed, report);
                var before = report.CountSkipped();
                var parts = VisibleParts.Find(area, coveredAreas);
                if (area.IsEmpty || (parts.Count == 1 && parts[0] == area))
                {
                    new LineMatcher(run, font, area, image, caret, measurer).Place(chunks, target);
                }
                else
                {
                    PlaceVisibleParts(run, font, area, parts, chunks, image, caret, measurer, target);
                }

                report.AddProblem(before, () =>
                    $"line at {run.Bounds}, {words} words, {TextColors.Describe(image, area, look.Foreground)}");
            }
        }

        return new PageScene(content.State.Bounds.Round(), placed, report);
    }

    /// <summary>
    /// Whether only a part of the line's height is in view. The limit leaves room for programs that report the font
    /// size as the height.
    /// </summary>
    private static bool IsCut(PixelRect line, PixelRect page, double lineHeight) =>
        (line.Top <= page.Top + 1 || line.Bottom >= page.Bottom - 1) && line.Height < lineHeight * 0.85;

    /// <summary>
    /// The pixels that belong to the line. Some programs report only the font size as its height, so it is extended
    /// to a full line, but not into the line below.
    /// </summary>
    private static PixelArea FindArea(
        IReadOnlyList<TextRun> runs, int index, TextFont font, ScreenImage image, IPageMeasurer measurer)
    {
        var bounds = runs[index].Bounds;
        var bottom = Math.Max(bounds.Bottom, bounds.Top + Math.Ceiling(measurer.GetLineHeight(font)));
        for (var i = index + 1; i < runs.Count && i <= index + 8; i++)
        {
            var next = runs[i].Bounds;
            if (next.Top > bounds.Top + (bounds.Height / 2) && next.Left < bounds.Right && next.Right > bounds.Left)
            {
                bottom = Math.Min(bottom, Math.Max(bounds.Bottom, next.Top));
                break;
            }
        }

        return PixelArea.Around(
            new PixelRect(
                bounds.Left - SideMargin, bounds.Top, bounds.Width + (2 * SideMargin), bottom - bounds.Top),
            image);
    }

    /// <summary>
    /// Emphasises what can be seen of a line below other windows. Each part stands for itself: its colours are measured
    /// there, and its first word has to be where the length of the text before it says.
    /// </summary>
    private static void PlaceVisibleParts(
        TextRun run,
        TextFont font,
        PixelArea area,
        IReadOnlyList<PixelArea> parts,
        IReadOnlyList<TextChunk> chunks,
        ScreenImage image,
        PixelRect caret,
        IPageMeasurer measurer,
        Target target)
    {
        var expected = parts.Count == 0 ? null : VisibleParts.Estimate(run.Text, run.Bounds, chunks, font, measurer);
        var next = 0;
        foreach (var part in expected is null ? [] : parts)
        {
            // At the ends of the line there is room already; at another window the letters must be clear of it.
            var left = part.Left == area.Left ? part.Left : part.Left + 1;
            var right = part.Right == area.Right ? part.Right : part.Right - 1;
            var first = next;
            while (first < chunks.Count && expected![first].Left < left)
            {
                first++;
            }

            var end = first;
            while (end < chunks.Count && expected![end].Right <= right)
            {
                end++;
            }

            SkipCovered(next, first);
            new LineMatcher(run, font, part, image, caret, measurer).PlacePart(
                [.. chunks.Take(first..end)],
                [.. expected!.Take(first..end).Select(place => place.Left)],
                startsLine: part.Left == area.Left && first == 0,
                endsLine: part.Right == area.Right,
                target);
            next = end;
        }

        SkipCovered(next, chunks.Count);

        void SkipCovered(int from, int to) =>
            target.Report.Skip(SkipReason.Covered, chunks.Take(from..to).Sum(chunk => chunk.Words.Count));
    }

    /// <summary>Where words may be drawn, and what is collected on the way.</summary>
    private sealed record Target(
        PixelRect Page,
        IReadOnlyList<PixelRect> Covered,
        PixelRect? Region,
        List<PlacedChunk> Placed,
        LayoutReport Report);

    /// <summary>A place where a chunk was found on screen; right and bottom are exclusive.</summary>
    private readonly record struct Found(int Left, int Right, int Top, int Bottom, double Baseline);

    private sealed class LineMatcher(
        TextRun run, TextFont font, PixelArea area, ScreenImage image, PixelRect caret, IPageMeasurer measurer)
    {
        private static readonly IReadOnlyList<EmphasizedWord> Plain = [];

        private readonly PixelArea _caret = PixelArea.Around(caret, image);
        private readonly double _space = measurer.Measure(" ", Plain, font).Advance;
        private Rgb _background;
        private Rgb _foreground;
        private int _inkDistance;

        /// <summary>Emphasises a line that can be seen as a whole.</summary>
        public void Place(IReadOnlyList<TextChunk> chunks, Target target)
        {
            if (FindColors(chunks, target))
            {
                Add(chunks, Find(chunks), target);
            }
        }

        /// <summary>Emphasises the words in a part of a line.</summary>
        /// <param name="chunks">The chunks that should lie completely inside the part.</param>
        /// <param name="expected">Where their letters should begin.</param>
        /// <param name="startsLine">Whether nothing can stand before the first chunk.</param>
        /// <param name="endsLine">Whether nothing can stand behind the last one.</param>
        /// <param name="target">Where to put the result.</param>
        public void PlacePart(
            IReadOnlyList<TextChunk> chunks, IReadOnlyList<double> expected, bool startsLine, bool endsLine, Target target)
        {
            if (chunks.Count == 0 || !FindColors(chunks, target))
            {
                return;
            }

            var ink = FindInkColumns();
            var gaps = FindGaps(ink, Math.Max(2, _space * 0.45), endsLine);
            for (var i = 0; i < chunks.Count; i++)
            {
                // Words are farther apart than this, so no word can be taken for its neighbour.
                var start = i == 0 && startsLine
                    ? Array.IndexOf(ink, true)
                    : FindNearest(gaps, expected[i] - area.Left, 2 + (_space * 0.75), gap => gap.End, after: -1)?.End ?? -1;
                IReadOnlyList<TextChunk> rest = [.. chunks.Skip(i)];
                var found = start < 0 ? new Found?[rest.Count] : Find(rest, ink, gaps, start);
                if (found[0] is not null)
                {
                    if (!endsLine && found[^1] is null)
                    {
                        // Right at the other window nobody can tell whether the word goes on below it.
                        target.Report.Skip(SkipReason.Covered, rest[^1].Words.Count);
                        (rest, found) = ([.. rest.SkipLast(1)], found[..^1]);
                    }

                    Add(rest, found, target);
                    return;
                }

                // Too close to the other window, or hidden by its shadow. The next one may do.
                target.Report.Skip(SkipReason.Covered, chunks[i].Words.Count);
            }
        }

        private bool FindColors(IReadOnlyList<TextChunk> chunks, Target target)
        {
            if (TextColors.FindBackground(image, area) is not { } background
                || TextColors.FindForeground(image, area, background, run.Look?.Foreground) is not { } foreground)
            {
                target.Report.Skip(SkipReason.Color, chunks.Sum(chunk => chunk.Words.Count));
                return false;
            }

            (_background, _foreground) = (background, foreground);
            _inkDistance = Math.Max(1, (int)(foreground.DistanceTo(background) * InkThreshold));
            return true;
        }

        private void Add(IReadOnlyList<TextChunk> chunks, Found?[] found, Target target)
        {
            var report = target.Report;
            var baselines = found.Where(place => place is not null).Select(place => place!.Value.Baseline).Order().ToList();
            var baseline = baselines.Count == 0 ? 0 : Math.Round(baselines[baselines.Count / 2]);

            for (var i = 0; i < chunks.Count; i++)
            {
                if (chunks[i].Words.Count == 0)
                {
                    continue;
                }

                if (!chunks[i].CanBeRedrawn)
                {
                    report.Skip(SkipReason.Characters, chunks[i].Words.Count);
                }
                else if (found[i] is not { } place || Math.Abs(place.Baseline - baseline) > 1.5)
                {
                    report.FirstMissed ??= $"word {i + 1} of the line at {run.Bounds}";
                    report.Skip(SkipReason.Place, chunks[i].Words.Count);
                }
                else
                {
                    Add(chunks[i], place, baseline, target);
                }
            }
        }

        private void Add(
            TextChunk chunk,
            Found place,
            double baseline,
            Target target)
        {
            var report = target.Report;

            // Smoothing colours one more pixel on each side.
            var mask = new PixelRect(
                place.Left - 1, place.Top - 1, place.Right - place.Left + 2, place.Bottom - place.Top + 2)
                .Intersect(target.Page.Round());
            if (target.Region?.Contains(mask) == false)
            {
                report.Skip(SkipReason.Outside, chunk.Words.Count);
                return;
            }

            if (target.Covered.Any(covered => !covered.Intersect(mask).IsEmpty))
            {
                report.Skip(SkipReason.Covered, chunk.Words.Count);
                return;
            }

            // Selected text, or a word in another colour: the line's colours are not those of this word.
            var pixels = PixelArea.Around(mask, image);
            var line = new PixelArea(pixels.Left, area.Top, pixels.Right, area.Bottom);
            if (TextColors.FindBackground(image, line, 0.35) != _background
                || !TextColors.IsPlausible(
                    TextColors.FindStrongest(image, pixels, _background), _background, _foreground))
            {
                report.Skip(SkipReason.Color, chunk.Words.Count);
                return;
            }

            var width = place.Right - place.Left;
            if (EmphasisFitter.FindLongest(chunk.Text, chunk.Words, wanted =>
                width >= measurer.Measure(chunk.Text, wanted, font).InkWidth * OverlayLayout.MinimumHorizontalScale)
                is not { } words)
            {
                report.Skip(SkipReason.Narrow, chunk.Words.Count);
                return;
            }

            var bold = measurer.Measure(chunk.Text, words, font);
            var scale = Math.Min(1, width / bold.InkWidth);
            target.Placed.Add(new PlacedChunk(
                chunk.Text,
                words,
                mask,
                place.Left - (bold.InkLeft * scale),
                baseline,
                scale,
                font,
                _foreground,
                _background));
            report.AddShown(chunk.Words.Count);
        }

        /// <summary>
        /// Walks through the line from left to right. Every word found gives an exact start for the next, so small
        /// differences between fonts and stretched spaces do not add up.
        /// </summary>
        private Found?[] Find(IReadOnlyList<TextChunk> chunks)
        {
            var ink = FindInkColumns();
            var gaps = FindGaps(ink, Math.Max(2, _space * 0.45), endsLine: true);
            var first = Array.IndexOf(ink, true);
            var found = Find(chunks, ink, gaps, first);
            if (first < 0 || found[0] is not null)
            {
                return found;
            }

            // The text before this one can reach into the line, above all if it is italic. Skip it if that helps.
            var leading = run.Text.Length - run.Text.TrimStart().Length;
            var expected = (int)(run.Bounds.Left - area.Left + (leading * _space));
            var other = Array.IndexOf(ink, true, Math.Clamp(expected, 0, ink.Length));
            var again = Find(chunks, ink, gaps, other);
            return again.Count(place => place is not null) > found.Count(place => place is not null) ? again : found;
        }

        private Found?[] Find(
            IReadOnlyList<TextChunk> chunks, bool[] ink, List<(int Start, int End)> gaps, int position)
        {
            var result = new Found?[chunks.Count];
            for (var i = 0; i < chunks.Count && position >= 0 && position < ink.Length; i++)
            {
                var metrics = measurer.Measure(chunks[i].Text, Plain, font);
                var tolerance = 2 + (metrics.InkWidth * 0.05);
                var expectedEnd = position + metrics.InkWidth;
                var gap = FindNearest(gaps, expectedEnd, tolerance, item => item.Start, position);
                if (gap is not null)
                {
                    result[i] = Check(position, gap.Value.Start, metrics);
                }
                else
                {
                    // Lost this word; go on only if the next one starts where it should.
                    var expectedNext = position + metrics.Advance + _space - metrics.InkLeft;
                    gap = FindNearest(gaps, expectedNext, tolerance + (_space / 2), item => item.End, position);
                }

                position = gap?.End ?? -1;
            }

            return result;
        }

        private static (int Start, int End)? FindNearest(
            List<(int Start, int End)> gaps,
            double expected,
            double tolerance,
            Func<(int Start, int End), int> edge,
            int after)
        {
            (int Start, int End)? best = null;
            var smallest = tolerance;
            foreach (var gap in gaps)
            {
                var distance = Math.Abs(edge(gap) - expected);
                if (gap.Start > after && distance <= smallest)
                {
                    (best, smallest) = (gap, distance);
                }
            }

            return best;
        }

        /// <summary>Confirms the height too and finds the baseline. Underlined or cut off words fail here.</summary>
        private Found? Check(int start, int end, TextMetrics metrics)
        {
            var (top, bottom) = (-1, -1);
            for (var y = area.Top; y < area.Bottom; y++)
            {
                for (var x = start; x < end; x++)
                {
                    if (IsInk(area.Left + x, y))
                    {
                        top = top < 0 ? y : top;
                        bottom = y + 1;
                        break;
                    }
                }
            }

            if (top < 0 || Math.Abs(bottom - top - metrics.InkHeight) > 2 + (metrics.InkHeight * 0.06))
            {
                return null;
            }

            var baseline = (top - metrics.InkTop + bottom - metrics.InkBottom) / 2;
            return new Found(area.Left + start, area.Left + end, top, bottom, baseline);
        }

        private bool IsInk(int x, int y) =>
            !(x >= _caret.Left && x < _caret.Right && y >= _caret.Top && y < _caret.Bottom)
            && image[x, y].DistanceTo(_background) >= _inkDistance;

        private bool[] FindInkColumns()
        {
            var ink = new bool[area.Width];
            for (var x = 0; x < ink.Length; x++)
            {
                for (var y = area.Top; y < area.Bottom && !ink[x]; y++)
                {
                    ink[x] = IsInk(area.Left + x, y);
                }
            }

            return ink;
        }

        /// <summary>
        /// Empty columns wide enough for a space. The end of the line counts as a gap of any width, but not the edge of
        /// another window: a word can go on below it.
        /// </summary>
        private static List<(int Start, int End)> FindGaps(bool[] ink, double minimum, bool endsLine)
        {
            var gaps = new List<(int Start, int End)>();
            var start = 0;
            for (var x = 0; x <= ink.Length; x++)
            {
                if (x < ink.Length && !ink[x])
                {
                    continue;
                }

                if ((x == ink.Length && endsLine) || x - start >= minimum)
                {
                    gaps.Add((start, x));
                }

                start = x + 1;
            }

            return gaps;
        }
    }
}
