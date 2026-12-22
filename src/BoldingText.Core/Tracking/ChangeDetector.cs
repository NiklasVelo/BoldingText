using BoldingText.Core.Capture;
using BoldingText.Core.Geometry;

namespace BoldingText.Core.Tracking;

public enum TargetChange
{
    None,

    /// <summary>Same size and content at another position: the overlay can simply follow.</summary>
    Moved,

    /// <summary>The drawn words no longer match and must disappear until the next capture.</summary>
    Invalidated,
}

public static class ChangeDetector
{
    public static TargetChange Compare(TargetState before, TargetState after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        var bounds = Compare(before.Bounds, after.Bounds);
        if (bounds == TargetChange.Invalidated
            || !string.Equals(before.Visible?.Text, after.Visible?.Text, StringComparison.Ordinal))
        {
            return TargetChange.Invalidated;
        }

        if (before.Visible is { } first && after.Visible is { } second)
        {
            // Compare the anchors relative to the element, so that moving the window does not look like scrolling.
            var expected = first.Anchor.Offset(
                after.Bounds.Left - before.Bounds.Left,
                after.Bounds.Top - before.Bounds.Top);
            if (!expected.IsCloseTo(second.Anchor))
            {
                return TargetChange.Invalidated;
            }
        }

        return bounds;
    }

    public static TargetChange Compare(PixelRect before, PixelRect after)
    {
        if (before.IsCloseTo(after))
        {
            return TargetChange.None;
        }

        return before.HasSameSizeAs(after) && !after.IsEmpty ? TargetChange.Moved : TargetChange.Invalidated;
    }
}
