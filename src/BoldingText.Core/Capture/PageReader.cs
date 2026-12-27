using BoldingText.Core.Geometry;

namespace BoldingText.Core.Capture;

/// <summary>Reads a page of another program. This is the only place that asks a page for text.</summary>
public static class PageReader
{
    /// <summary>Protects against programs that report endless lines.</summary>
    public const int MaximumLines = 1000;

    /// <summary>Reads the visible text.</summary>
    /// <param name="page">The page.</param>
    /// <param name="budget">Limits the time.</param>
    /// <param name="isOutdated">
    /// Asked with the lines and their places, before anything more is asked about them. As long as it says yes, they are read
    /// again. It has to give up by itself.
    /// </param>
    /// <param name="isKnown">Tells for which lines nothing more has to be asked. They are left out of the result.</param>
    /// <returns>Null if there is no text in view.</returns>
    public static PageContent? Read(
        IPageSource page,
        ReadBudget budget,
        Func<IReadOnlyList<(string Text, PixelRect Bounds)>, bool>? isOutdated = null,
        Func<string, PixelRect, bool>? isKnown = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(budget);
        budget.Check();
        var bounds = page.GetBounds();
        if (bounds.IsEmpty)
        {
            return null;
        }

        var leftOut = new List<string>();
        var lines = ReadLines(page, bounds, budget, leftOut);
        while (isOutdated is not null && isOutdated([.. lines.Select(line => (line.Text, line.Bounds))]))
        {
            leftOut.Clear();
            lines = ReadLines(page, bounds, budget, leftOut);
        }

        if (lines.TrueForAll(line => string.IsNullOrWhiteSpace(line.Text)))
        {
            return null;
        }

        lines.RemoveAll(line => isKnown?.Invoke(line.Text, line.Bounds) == true);
        return new PageContent(bounds, FindRuns(page, lines, budget), leftOut);
    }

    private static List<(IPageLine Line, string Text, PixelRect Bounds)> ReadLines(
        IPageSource page, PixelRect bounds, ReadBudget budget, List<string> leftOut)
    {
        var lines = new List<(IPageLine Line, string Text, PixelRect Bounds)>();
        foreach (var line in page.GetVisibleLines().Take(MaximumLines))
        {
            budget.Check();
            var area = LinePlace.Find(line.GetRectangles());
            if (area.Intersect(bounds).IsEmpty)
            {
                leftOut.Add("no clear place, reported " + string.Join(" + ", line.GetRectangles()));
                continue;
            }

            var text = line.GetText();
            if (LinePlace.HasRoomFor(text, area))
            {
                lines.Add((line, text, area));
            }
            else
            {
                leftOut.Add($"out of view, {text.Length} characters at {area}");
            }
        }

        return lines;
    }

    private static List<TextRun> FindRuns(
        IPageSource page, List<(IPageLine Line, string Text, PixelRect Bounds)> lines, ReadBudget budget)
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
                runs.Add(new TextRun(lines[i].Text, lines[i].Bounds, look));
                continue;
            }

            foreach (var piece in page.SplitByLook(lines[i].Line))
            {
                budget.Check();
                var area = LinePlace.Find(piece.GetRectangles());
                var text = area.IsEmpty ? string.Empty : piece.GetText();
                if (!area.IsEmpty && LinePlace.HasRoomFor(text, area))
                {
                    runs.Add(new TextRun(text, area, page.GetLook(piece, piece)));
                }
            }
        }

        return runs;
    }
}
