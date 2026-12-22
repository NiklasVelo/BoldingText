using BoldingText.Core.Geometry;
using BoldingText.Core.Tracking;

namespace BoldingText.Core.Capture;

/// <summary>Text of one look in one line.</summary>
public sealed record TextRun(string Text, PixelRect Bounds, ReportedLook? Look)
{
    /// <summary>Leaves out the text so that it cannot end up in a log or an error message.</summary>
    public override string ToString() => $"{nameof(TextRun)} ({Text.Length} characters)";
}

/// <summary>A line as it is compared to notice changes.</summary>
public sealed record PageLineState(string Text, PixelRect Bounds)
{
    /// <summary>Leaves out the text so that it cannot end up in a log or an error message.</summary>
    public override string ToString() => $"{nameof(PageLineState)} ({Text.Length} characters)";
}

public sealed record PageState(PixelRect Bounds, IReadOnlyList<PageLineState> Lines)
{
    public override string ToString() => $"{nameof(PageState)} ({Lines.Count} lines)";

    public TargetChange CompareTo(PageState after)
    {
        ArgumentNullException.ThrowIfNull(after);
        var change = ChangeDetector.Compare(Bounds, after.Bounds);
        if (change == TargetChange.Invalidated || Lines.Count != after.Lines.Count)
        {
            return TargetChange.Invalidated;
        }

        var (x, y) = (after.Bounds.Left - Bounds.Left, after.Bounds.Top - Bounds.Top);
        for (var i = 0; i < Lines.Count; i++)
        {
            if (!string.Equals(Lines[i].Text, after.Lines[i].Text, StringComparison.Ordinal)
                || !Lines[i].Bounds.Offset(x, y).IsCloseTo(after.Lines[i].Bounds, 1))
            {
                return TargetChange.Invalidated;
            }
        }

        return change;
    }
}

/// <summary>What <see cref="PageReader.ReadMarks"/> compares; holds no text.</summary>
public sealed record PageMarks(PixelRect Bounds, IReadOnlyList<PixelRect> Rectangles)
{
    public TargetChange CompareTo(PageMarks after)
    {
        ArgumentNullException.ThrowIfNull(after);
        var change = ChangeDetector.Compare(Bounds, after.Bounds);
        if (change == TargetChange.Invalidated || Rectangles.Count != after.Rectangles.Count)
        {
            return TargetChange.Invalidated;
        }

        var (x, y) = (after.Bounds.Left - Bounds.Left, after.Bounds.Top - Bounds.Top);
        for (var i = 0; i < Rectangles.Count; i++)
        {
            if (!Rectangles[i].Offset(x, y).IsCloseTo(after.Rectangles[i], 1))
            {
                return TargetChange.Invalidated;
            }
        }

        return change;
    }
}

/// <param name="State">For later comparison.</param>
/// <param name="Runs">The text to emphasise.</param>
/// <param name="ProtectedAreas">Areas of password fields and of fields that gave no clear answer.</param>
/// <param name="Marks">For later comparison without reading text.</param>
/// <param name="Lines">The lines of <paramref name="State"/>, to look at them again.</param>
/// <param name="LeftOut">Where lines were not used, and why. Holds no text.</param>
public sealed record PageContent(
    PageState State, IReadOnlyList<TextRun> Runs, IReadOnlyList<PixelRect> ProtectedAreas, PageMarks Marks,
    IReadOnlyList<IPageLine>? Lines = null,
    IReadOnlyList<string>? LeftOut = null)
{
    public override string ToString() => $"{nameof(PageContent)} ({Runs.Count} runs)";
}

public sealed record PageResult(CaptureStatus Status, PageContent? Content = null);

/// <summary>The time a reading may take. Checked between requests; a single request cannot be interrupted.</summary>
public sealed class ReadBudget(TimeSpan limit, Func<TimeSpan> clock, CancellationToken cancellationToken = default)
{
    private readonly TimeSpan _end = clock() + limit;

    /// <exception cref="TimeoutException">The time is over.</exception>
    /// <exception cref="OperationCanceledException">The reading is no longer wanted.</exception>
    public void Check()
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (clock() > _end)
        {
            throw new TimeoutException();
        }
    }
}
