using BoldingText.Core.Formatting;
using BoldingText.Core.Geometry;

namespace BoldingText.Core.Capture;

/// <summary>Reads a target. This is the only place that asks a target for text.</summary>
public static class TextCapture
{
    /// <summary>Only an explicit "no" counts; an element that does not answer is treated like a password field.</summary>
    public static bool MayRead(ITextTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.IsPassword == false;
    }

    /// <summary>Reads just enough to notice changes; null if the target must not be read.</summary>
    public static TargetState? ReadState(ITextTarget target)
    {
        if (!MayRead(target))
        {
            return null;
        }

        var bounds = target.GetBounds();
        return new TargetState(bounds, bounds.IsEmpty ? null : target.GetVisibleText());
    }

    public static CaptureResult Capture(
        ITextTarget target,
        EmphasisOptions options,
        CancellationToken cancellationToken = default)
    {
        var before = ReadState(target);
        if (before is null)
        {
            return new CaptureResult(CaptureStatus.Refused);
        }

        if (before.Visible is null)
        {
            return new CaptureResult(CaptureStatus.Empty);
        }

        var words = new List<CapturedWord>();
        foreach (var line in target.GetVisibleLines())
        {
            var text = line.Text;
            foreach (var word in WordEmphasizer.Analyze(text, options))
            {
                cancellationToken.ThrowIfCancellationRequested();

                // A word in several pieces (wrapped inside, or mixed directions) cannot be redrawn in one go.
                var parts = line.Locate(word.Start, word.Length);
                if (parts.Count == 1 && !parts[0].IsEmpty && !parts[0].Intersect(before.Bounds).IsEmpty)
                {
                    words.Add(new CapturedWord(text.Substring(word.Start, word.Length), word.EmphasisLength, parts[0]));
                }
            }
        }

        // The words were located one by one. If anything moved meanwhile, their positions do not fit together.
        var after = ReadState(target);
        if (after is null)
        {
            return new CaptureResult(CaptureStatus.Refused);
        }

        return Tracking.ChangeDetector.Compare(before, after) == Tracking.TargetChange.None
            ? new CaptureResult(CaptureStatus.Success, new TextSnapshot(after, words))
            : new CaptureResult(CaptureStatus.Unstable);
    }
}
