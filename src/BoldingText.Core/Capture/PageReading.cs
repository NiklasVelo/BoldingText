using BoldingText.Core.Geometry;

namespace BoldingText.Core.Capture;

/// <summary>Text of one look in one line.</summary>
public sealed record TextRun(string Text, PixelRect Bounds, ReportedLook? Look)
{
    /// <summary>Leaves out the text so that it cannot end up in a log or an error message.</summary>
    public override string ToString() => $"{nameof(TextRun)} ({Text.Length} characters)";
}

/// <param name="Bounds">The part of the page in view.</param>
/// <param name="Runs">The text to emphasise.</param>
/// <param name="LeftOut">Where lines were not used, and why. Holds no text.</param>
public sealed record PageContent(PixelRect Bounds, IReadOnlyList<TextRun> Runs, IReadOnlyList<string> LeftOut)
{
    /// <summary>The same content with places relative to another point, such as the corner of its window.</summary>
    public PageContent Offset(double x, double y) => this with
    {
        Bounds = Bounds.Offset(x, y),
        Runs = [.. Runs.Select(run => run with { Bounds = run.Bounds.Offset(x, y) })],
    };

    public override string ToString() => $"{nameof(PageContent)} ({Runs.Count} runs)";
}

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
