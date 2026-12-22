namespace BoldingText.Core.Tracking;

/// <summary>
/// Decides how closely to watch a window. Scrolling and typing come from the keyboard, the mouse or a touch screen, so
/// without any input and without changes there is little to see, and checks can be rare.
/// </summary>
public sealed class Attention(TimeSpan calmAfter)
{
    private TimeSpan _lastChange;

    /// <summary>Call this whenever something in the window has changed.</summary>
    public void Notice(TimeSpan now) => _lastChange = now;

    /// <param name="now">The current time.</param>
    /// <param name="sinceInput">Time since the last input anywhere on the computer.</param>
    public bool IsCalm(TimeSpan now, TimeSpan sinceInput) => sinceInput >= calmAfter && now - _lastChange >= calmAfter;
}
