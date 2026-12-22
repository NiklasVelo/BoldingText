using BoldingText.Core.Geometry;
using BoldingText.Core.Tracking;

namespace BoldingText.Core.Targets;

/// <summary>What Windows says about a visible window, enough to decide whether it is one to read in.</summary>
/// <param name="Window">Handle and place.</param>
/// <param name="IsOwn">Whether it belongs to this app, other than the sample text.</param>
/// <param name="IsShell">Whether it is the desktop, the taskbar, the start menu or the task switcher.</param>
/// <param name="IsTool">Whether it is a small helper such as a tooltip or a floating palette.</param>
/// <param name="HasCaption">Whether it has a title bar.</param>
/// <param name="HasOwner">Whether it belongs to another window, such as a menu or a dialog.</param>
public readonly record struct WindowFacts(
    StackedWindow Window, bool IsOwn, bool IsShell, bool IsTool, bool HasCaption, bool HasOwner);

/// <summary>Decides which windows are emphasised while the app is switched on, and in which order.</summary>
public static class WindowChooser
{
    /// <summary>Every window costs memory and time. Nobody reads in more of them at once.</summary>
    public const int MaximumWindows = 12;

    private const double MinimumWidth = 120;
    private const double MinimumHeight = 60;

    /// <summary>
    /// All windows of other programs of which something can be seen, the one in front first. Menus and tooltips are left
    /// out: they are gone before their text could be read.
    /// </summary>
    /// <param name="windows">The visible windows from the top one to the lowest.</param>
    /// <param name="front">The window in front, or 0. Windows that always stay on top can lie above it.</param>
    public static IReadOnlyList<nint> Choose(IReadOnlyList<WindowFacts> windows, nint front)
    {
        ArgumentNullException.ThrowIfNull(windows);
        var chosen = new List<nint>();
        var covering = new List<PixelRect>();
        foreach (var facts in windows)
        {
            var window = facts.Window;
            if (!window.IsVisible || window.IsOverlay)
            {
                continue;
            }

            if (IsReadable(facts) && !Stacking.IsHidden(window.Bounds, covering))
            {
                chosen.Add(window.Handle);
            }

            covering.Add(window.Bounds);
        }

        return [.. chosen.OrderBy(window => window == front ? 0 : 1).Take(MaximumWindows)];
    }

    private static bool IsReadable(WindowFacts facts) =>
        facts is { IsOwn: false, IsShell: false, IsTool: false }
        && (facts.HasCaption || !facts.HasOwner)
        && facts.Window.Bounds is { Width: >= MinimumWidth, Height: >= MinimumHeight };
}
