using BoldingText.Core.Geometry;

namespace BoldingText.Core.Tracking;

/// <summary>A window above the target.</summary>
/// <param name="Handle">The window.</param>
/// <param name="IsVisible">Whether Windows shows it. Its content can still be fully transparent.</param>
/// <param name="Bounds">Its place on screen.</param>
/// <param name="IsOverlay">Whether it is an overlay of this app, above whichever window.</param>
public readonly record struct StackedWindow(nint Handle, bool IsVisible, PixelRect Bounds, bool IsOverlay = false);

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

    /// <summary>
    /// Whether something that was covered can be seen now. Its words were left out and have to be added.
    /// </summary>
    public static bool IsUncovered(IReadOnlyList<PixelRect> before, IReadOnlyList<PixelRect> now)
    {
        ArgumentNullException.ThrowIfNull(before);
        return before.Any(old => !now.Any(area => area.Intersect(old).IsCloseTo(old, 1)));
    }
}
