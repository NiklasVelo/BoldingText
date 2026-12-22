namespace BoldingText.Core.Targets;

/// <param name="Handle">The window in front, or 0.</param>
/// <param name="RootOwner">The window it belongs to in the end, such as the editor of a "Find" dialog; itself if none.</param>
/// <param name="IsOwn">Whether it is a window of this app.</param>
/// <param name="IsShell">Whether it is the desktop, the taskbar, the start menu or the task switcher.</param>
/// <param name="IsShown">Whether it can be seen.</param>
public readonly record struct FrontWindow(nint Handle, nint RootOwner, bool IsOwn, bool IsShell, bool IsShown)
{
    /// <summary>Whether it is a window of another program with content of its own.</summary>
    public bool IsUsable => Handle != 0 && !IsOwn && !IsShell && IsShown;
}

/// <summary>Decides when the emphasis moves on to another window.</summary>
public static class FollowDecision
{
    /// <summary>
    /// It follows to every window of another program. It stays while the user is in the app's own settings (so that
    /// changes can be seen at once), in the start menu, or in a dialog of the emphasised window.
    /// </summary>
    /// <param name="isEnabled">Whether the emphasis is switched on.</param>
    /// <param name="front">The window in front.</param>
    /// <param name="current">The window emphasised now, or 0.</param>
    public static bool ShouldMoveTo(bool isEnabled, FrontWindow front, nint current) =>
        isEnabled && front.IsUsable && front.Handle != current && (current == 0 || front.RootOwner != current);
}
