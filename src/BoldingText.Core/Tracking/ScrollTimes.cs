namespace BoldingText.Core.Tracking;

/// <summary>All times that decide when emphasis is hidden while a page is scrolled, and when old emphasis has to go.</summary>
public static class ScrollTimes
{
    /// <summary>
    /// For this long after the wheel or a key, a program can begin to scroll. If nothing has moved by then, as at the end of a
    /// page, the emphasis comes back.
    /// </summary>
    public static readonly TimeSpan Response = TimeSpan.FromMilliseconds(150);

    /// <summary>If nothing has moved for this long, the page stands. Shorter, and it would blink during a slow glide.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(80);

    /// <summary>Shortest pause between two looks at a window whose emphasis is hidden.</summary>
    public static readonly TimeSpan LookInterval = TimeSpan.FromMilliseconds(15);

    /// <summary>
    /// If nobody has used the computer for this long, what moves is not being scrolled by hand. Then the emphasis moves along
    /// instead, so that text that never rests does not lose it for good.
    /// </summary>
    public static readonly TimeSpan Attended = TimeSpan.FromSeconds(2);

    /// <summary>For this long after a letter was typed, the space bar writes, and lines that move make room for new text.</summary>
    public static readonly TimeSpan Typing = TimeSpan.FromSeconds(1.5);

    /// <summary>For this long, words below another window are kept although they cannot be seen in the picture.</summary>
    public static readonly TimeSpan Covered = TimeSpan.FromSeconds(1);
}
