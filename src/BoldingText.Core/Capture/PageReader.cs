using BoldingText.Core.Geometry;

namespace BoldingText.Core.Capture;

/// <summary>Reads a page of another program. This is the only place that asks a page for text.</summary>
public static class PageReader
{
    /// <summary>Protects against programs that report endless lines.</summary>
    public const int MaximumLines = 1000;

    /// <summary>Reads the visible text without anything that is or could be a password.</summary>
    /// <param name="page">The page.</param>
    /// <param name="withLooks">False if the result is only compared; saves the questions about fonts.</param>
    /// <param name="budget">Limits the time.</param>
    public static PageResult Read(IPageSource page, bool withLooks, ReadBudget budget)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(budget);

        // Before anything else, and only a clear "no" counts.
        if (page.IsPassword != false)
        {
            return new PageResult(CaptureStatus.Refused);
        }

        budget.Check();
        if (page.GetFields() is not { } fields)
        {
            return new PageResult(CaptureStatus.Refused);
        }

        var secret = fields.Where(field => field.IsPassword != false).ToList();
        var secretAreas = secret.Select(field => field.Bounds).Where(area => !area.IsEmpty).ToList();

        budget.Check();
        var bounds = page.GetBounds();
        if (bounds.IsEmpty)
        {
            return new PageResult(CaptureStatus.Empty);
        }

        var leftOut = 0;
        var lines = new List<(IPageLine Line, PixelRect Bounds)>();
        foreach (var line in page.GetVisibleLines().Take(MaximumLines))
        {
            budget.Check();
            var area = Join(line.GetRectangles());
            if (!area.Intersect(bounds).IsEmpty && MayRead(line, area, secret))
            {
                lines.Add((line, area));
            }
            else
            {
                leftOut++;
            }
        }

        var states = new List<PageLineState>(lines.Count);
        foreach (var (line, area) in lines)
        {
            budget.Check();
            states.Add(new PageLineState(line.GetText(), area));
        }

        if (states.All(state => string.IsNullOrWhiteSpace(state.Text)))
        {
            return new PageResult(CaptureStatus.Empty);
        }

        var runs = withLooks ? FindRuns(page, lines, states, budget) : [];
        budget.Check();
        var marks = new PageMarks(bounds, page.GetMarks());
        return new PageResult(
            CaptureStatus.Success, new PageContent(new PageState(bounds, states), runs, secretAreas, marks, leftOut));
    }

    /// <summary>A quick look at whether something moved; null if the page must not be read (any more).</summary>
    public static PageMarks? ReadMarks(IPageSource page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.IsPassword == false ? new PageMarks(page.GetBounds(), page.GetMarks()) : null;
    }

    private static List<TextRun> FindRuns(
        IPageSource page,
        List<(IPageLine Line, PixelRect Bounds)> lines,
        List<PageLineState> states,
        ReadBudget budget)
    {
        var looks = LookResolver.Resolve(lines.Count, (first, last) =>
        {
            budget.Check();
            return page.GetLook(lines[first].Line, lines[last].Line);
        });

        var runs = new List<TextRun>();
        for (var i = 0; i < lines.Count; i++)
        {
            if (looks[i] is { } look)
            {
                runs.Add(new TextRun(states[i].Text, states[i].Bounds, look));
                continue;
            }

            // The pieces lie inside a line that may be read, so they may be read too.
            foreach (var piece in page.SplitByLook(lines[i].Line))
            {
                budget.Check();
                var area = Join(piece.GetRectangles());
                if (!area.IsEmpty)
                {
                    runs.Add(new TextRun(piece.GetText(), area, page.GetLook(piece, piece)));
                }
            }
        }

        return runs;
    }

    private static bool MayRead(IPageLine line, PixelRect area, List<IPageField> secret)
    {
        foreach (var field in secret)
        {
            if (!area.Intersect(field.Bounds).IsEmpty || field.Touches(line) != false)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>One rectangle around the pieces of a line; empty if they do not lie side by side.</summary>
    private static PixelRect Join(IReadOnlyList<PixelRect> pieces)
    {
        PixelRect all = default;
        foreach (var piece in pieces)
        {
            if (piece.IsEmpty)
            {
                continue;
            }

            if (all.IsEmpty)
            {
                all = piece;
                continue;
            }

            var common = Math.Min(all.Bottom, piece.Bottom) - Math.Max(all.Top, piece.Top);
            if (common < Math.Min(all.Height, piece.Height) / 2)
            {
                return default;
            }

            var left = Math.Min(all.Left, piece.Left);
            var top = Math.Min(all.Top, piece.Top);
            all = new PixelRect(
                left, top, Math.Max(all.Right, piece.Right) - left, Math.Max(all.Bottom, piece.Bottom) - top);
        }

        return all;
    }
}
