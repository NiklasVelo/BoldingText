using BoldingText.Core.Geometry;

namespace BoldingText.Core.Tracking;

/// <summary>A window above the target.</summary>
/// <param name="Handle">The window.</param>
/// <param name="IsVisible">Whether Windows shows it. Its content can still be fully transparent.</param>
/// <param name="Bounds">Its place on screen.</param>
/// <param name="IsOverlay">
/// Whether it only lies above others without hiding them: an overlay of this app above whichever window, or one of another
/// program that lets clicks through.
/// </param>
/// <param name="IsTopmost">Whether it belongs to the group of windows that always stay above all others.</param>
public readonly record struct StackedWindow(
    nint Handle, bool IsVisible, PixelRect Bounds, bool IsOverlay = false, bool IsTopmost = false);

/// <summary>Why the overlay has to be put in another place among the windows.</summary>
public enum OrderFault
{
    /// <summary>It is where it belongs.</summary>
    None,

    /// <summary>Its window has come above it. Its emphasis cannot be seen.</summary>
    BelowTarget,

    /// <summary>Another window lies between the two. The emphasis could be seen on that one.</summary>
    WindowBetween,

    /// <summary>All is right now, but the next click on its window would bring that above the overlay.</summary>
    CouldSink,
}

/// <summary>
/// Keeps the overlay in place among the windows. It must not belong to the other program's window (Windows would then
/// tie the input of both programs together), so its place has to be checked and corrected.
/// </summary>
public static class Stacking
{
    /// <summary>Whether no visible window lies between the target and the overlay.</summary>
    /// <param name="aboveTarget">The windows above the target, starting directly above it.</param>
    /// <param name="overlay">The overlay.</param>
    public static bool IsInPlace(IEnumerable<StackedWindow> aboveTarget, nint overlay)
    {
        ArgumentNullException.ThrowIfNull(aboveTarget);
        foreach (var window in aboveTarget)
        {
            if (window.Handle == overlay)
            {
                return true;
            }

            if (window.IsVisible)
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether the overlay should belong to the windows that always stay on top. Windows brings a window to the front of its
    /// group with every click on it, so an overlay in the same group is below it until somebody notices. In the group above,
    /// that cannot happen. Only for the first window below that group: the overlay must never lie above another window.
    /// </summary>
    /// <param name="target">The window with the text.</param>
    /// <param name="aboveTarget">The windows above it.</param>
    /// <param name="overlay">The overlay.</param>
    public static bool BelongsOnTop(StackedWindow target, IEnumerable<StackedWindow> aboveTarget, nint overlay)
    {
        ArgumentNullException.ThrowIfNull(aboveTarget);
        return !target.IsTopmost
            && aboveTarget.All(window => !window.IsVisible || window.Handle == overlay || window.IsTopmost);
    }

    /// <summary>What is wrong with the place of the overlay among the windows.</summary>
    /// <param name="aboveTarget">The windows above the target, starting directly above it.</param>
    /// <param name="overlay">The overlay.</param>
    /// <param name="belongsOnTop">See <see cref="BelongsOnTop"/>; false if Windows does not let it.</param>
    public static OrderFault FindFault(IReadOnlyList<StackedWindow> aboveTarget, nint overlay, bool belongsOnTop)
    {
        ArgumentNullException.ThrowIfNull(aboveTarget);
        return !aboveTarget.Any(window => window.Handle == overlay) ? OrderFault.BelowTarget
            : !IsInPlace(aboveTarget, overlay) ? OrderFault.WindowBetween
            : belongsOnTop && !aboveTarget.First(window => window.Handle == overlay).IsTopmost ? OrderFault.CouldSink
            : OrderFault.None;
    }

    /// <summary>
    /// The visible windows that cover a part of the page. Overlays never count, not even those above other windows: they
    /// are transparent, stay open while they are switched off, and may then lie far away from their window. Where one
    /// draws something, it does so on its own window, and that one counts.
    /// </summary>
    public static IReadOnlyList<StackedWindow> FindCovering(
        IEnumerable<StackedWindow> aboveTarget, nint overlay, PixelRect page) =>
    [
        .. aboveTarget.Where(window =>
            window.IsVisible && !window.IsOverlay && window.Handle != overlay && !window.Bounds.Intersect(page).IsEmpty),
    ];

    /// <summary>The areas of the page that other windows cover.</summary>
    public static IReadOnlyList<PixelRect> FindCovered(
        IEnumerable<StackedWindow> aboveTarget, nint overlay, PixelRect page) =>
        [.. FindCovering(aboveTarget, overlay, page).Select(window => window.Bounds.Intersect(page))];

    /// <summary>The window that a turn of the mouse wheel at this place reaches; 0 if there is none.</summary>
    /// <param name="all">All windows from the top one to the lowest.</param>
    /// <param name="x">Pixels from the left.</param>
    /// <param name="y">Pixels from the top.</param>
    public static nint FindAt(IReadOnlyList<StackedWindow> all, double x, double y) => all.FirstOrDefault(window =>
        window.IsVisible && !window.IsOverlay
        && x >= window.Bounds.Left && x < window.Bounds.Right && y >= window.Bounds.Top && y < window.Bounds.Bottom).Handle;

    /// <summary>The windows above another one, starting directly above it.</summary>
    /// <param name="all">All windows from the top one to the lowest.</param>
    /// <param name="target">The window.</param>
    public static IReadOnlyList<StackedWindow> Above(IReadOnlyList<StackedWindow> all, nint target)
    {
        ArgumentNullException.ThrowIfNull(all);
        return [.. all.TakeWhile(window => window.Handle != target).Reverse()];
    }

    /// <summary>
    /// Whether everything that was covered still is. If not, nobody has compared the words there with the last picture.
    /// </summary>
    public static bool AreStillCovered(IReadOnlyList<PixelRect> before, IReadOnlyList<PixelRect> now)
    {
        ArgumentNullException.ThrowIfNull(before);
        return before.All(area => IsHidden(area, now));
    }

    /// <summary>Whether nothing of an area can be seen below the others.</summary>
    public static bool IsHidden(PixelRect area, IReadOnlyList<PixelRect> covering)
    {
        ArgumentNullException.ThrowIfNull(covering);
        var parts = new List<PixelRect> { area };
        foreach (var cover in covering)
        {
            parts = [.. parts.SelectMany(part => Subtract(part, cover))];
        }

        return parts.TrueForAll(part => part.IsEmpty);
    }

    private static IEnumerable<PixelRect> Subtract(PixelRect area, PixelRect cover)
    {
        var hidden = area.Intersect(cover);
        if (hidden.IsEmpty)
        {
            return [area];
        }

        PixelRect[] rest =
        [
            area with { Height = hidden.Top - area.Top },
            area with { Top = hidden.Bottom, Height = area.Bottom - hidden.Bottom },
            hidden with { Left = area.Left, Width = hidden.Left - area.Left },
            hidden with { Left = hidden.Right, Width = area.Right - hidden.Right },
        ];
        return rest.Where(part => !part.IsEmpty);
    }
}
