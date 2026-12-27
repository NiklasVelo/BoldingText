using System.IO;

namespace BoldingText.StartTest;

/// <summary>Looks through a film for moments in which the emphasis was missing.</summary>
internal static class Flicker
{
    /// <summary>Less of the emphasis than this can be seen as blinking.</summary>
    private const double Complete = 0.9;

    /// <summary>
    /// Writes down how steady the emphasis was, and fails if it was missing for longer than allowed. Pictures that show other
    /// text, such as a page on its way while scrolling, are counted but not judged.
    /// </summary>
    /// <param name="when">What happened during the film, for the log.</param>
    /// <param name="frames">The film.</param>
    /// <param name="with">The same place at the end, emphasised.</param>
    /// <param name="without">The same place at the end, in its original look.</param>
    /// <param name="limit">The longest gap allowed; null if it is only measured.</param>
    /// <param name="log">For the measurements.</param>
    /// <param name="outputFolder">For the worst picture.</param>
    /// <param name="name">The part of the test.</param>
    public static void Check(
        string when,
        List<(TimeSpan Time, Picture Picture)> frames,
        Picture with,
        Picture without,
        TimeSpan? limit,
        Log log,
        string outputFolder,
        string name)
    {
        var (judged, incomplete, lowest, worst) = (0, 0, 1.0, -1);
        var (gap, longest) = (TimeSpan.Zero, TimeSpan.Zero);
        TimeSpan? begin = null, first = null;
        var moments = new List<string>();
        for (var i = 0; i < frames.Count; i++)
        {
            if (frames[i].Picture.MeasureEmphasis(with, without) is not { } share)
            {
                continue;
            }

            judged++;
            first ??= frames[i].Time;
            if (share < lowest)
            {
                (lowest, worst) = (share, i);
            }

            if (share < Complete)
            {
                incomplete++;
                moments.Add(FormattableString.Invariant($"{share:P0} at {frames[i].Time.TotalMilliseconds:0} ms")
                    + (frames[i].Picture.Circumstances == Picture.Unknown ? string.Empty : $" ({frames[i].Picture.Circumstances})"));
                begin ??= frames[i].Time;

                // Until the next picture that is complete, as far as anybody knows.
                gap = (i + 1 < frames.Count ? frames[i + 1].Time : frames[i].Time) - begin.Value;
                longest = gap > longest ? gap : longest;
            }
            else
            {
                begin = null;
            }
        }

        log.Write(FormattableString.Invariant(
            $"Measured: {when}, the emphasis was incomplete in {incomplete} of {judged} pictures ({frames.Count} taken in {frames[^1].Time.TotalMilliseconds:0} ms), for at most {longest.TotalMilliseconds:0} ms at a time; lowest share {lowest:P0}; the first picture with the text in its final place was taken after {(first ?? TimeSpan.Zero).TotalMilliseconds:0} ms."));
        if (moments.Count > 0)
        {
            if (limit is not null)
            {
                AppDriver.Save(frames[worst].Picture, Path.Combine(outputFolder, $"{name}-gap.png"));
            }

            log.Write($"Measured: {when}, incomplete: {string.Join(", ", moments.Take(12))}{(moments.Count > 12 ? ", ..." : string.Empty)}.");
        }

        if (limit is not { } allowed)
        {
            return;
        }

        if (judged < 3)
        {
            throw new StartTestException($"Only {judged} of {frames.Count} pictures could be judged {when}. Emphasised and original text: {PageTest.DescribeInk(with, without)}.");
        }

        if (longest > allowed)
        {
            throw new StartTestException(FormattableString.Invariant(
                $"Expected: {when}, the emphasis is missing for at most {allowed.TotalMilliseconds:0} ms at a time. Actual: {longest.TotalMilliseconds:0} ms."));
        }
    }
}
