namespace BoldingText.Core.Targets;

public enum ToggleAction
{
    /// <summary>The app's own test window is in front; switch its own overlay.</summary>
    ToggleOwnWindow,

    /// <summary>Emphasise the window in front, and stop with any other.</summary>
    Start,

    /// <summary>Switch the overlay off.</summary>
    Stop,

    /// <summary>There is no window to work with.</summary>
    ReportNoWindow,
}

/// <summary>What the keyboard shortcut does.</summary>
public static class ToggleDecision
{
    /// <param name="active">The window in front, or 0.</param>
    /// <param name="isShell">Whether that is the desktop or the taskbar.</param>
    /// <param name="own">The test window.</param>
    /// <param name="current">The window emphasised now, or 0.</param>
    public static ToggleAction Decide(nint active, bool isShell, nint own, nint current)
    {
        if (active == 0 || isShell)
        {
            return current != 0 ? ToggleAction.Stop : ToggleAction.ReportNoWindow;
        }

        if (active == own)
        {
            return ToggleAction.ToggleOwnWindow;
        }

        return active == current ? ToggleAction.Stop : ToggleAction.Start;
    }
}
