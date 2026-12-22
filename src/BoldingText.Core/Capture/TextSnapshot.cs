using BoldingText.Core.Geometry;

namespace BoldingText.Core.Capture;

/// <summary>What is compared to notice that a target has changed.</summary>
public sealed record TargetState(PixelRect Bounds, VisibleText? Visible)
{
    public override string ToString() => $"{nameof(TargetState)} ({Bounds}, {Visible})";
}

/// <summary>A word on screen with its emphasised beginning.</summary>
public sealed record CapturedWord(string Text, int EmphasisLength, PixelRect Bounds)
{
    /// <summary>Leaves out the text so that it cannot end up in a log or an error message.</summary>
    public override string ToString() => $"{nameof(CapturedWord)} ({Text.Length} characters)";
}

/// <summary>The words of a target at one moment.</summary>
public sealed record TextSnapshot(TargetState State, IReadOnlyList<CapturedWord> Words)
{
    public override string ToString() => $"{nameof(TextSnapshot)} ({Words.Count} words)";
}

public enum CaptureStatus
{
    /// <summary>The snapshot is complete and consistent.</summary>
    Success,

    /// <summary>The element is a password field or could be one; its text was not read.</summary>
    Refused,

    /// <summary>The element is not visible or has no visible text.</summary>
    Empty,

    /// <summary>The target changed during the capture; try again.</summary>
    Unstable,

    /// <summary>Reading took too long and was given up.</summary>
    TimedOut,
}

public sealed record CaptureResult(CaptureStatus Status, TextSnapshot? Snapshot = null);
