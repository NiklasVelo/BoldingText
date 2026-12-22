namespace BoldingText.Core.Geometry;

/// <summary>
/// Maps physical screen pixels to device-independent units inside an overlay window.
/// </summary>
/// <remarks>
/// The scale is the one of the monitor the overlay is on. Coordinates may be negative:
/// monitors to the left of or above the primary one start below zero.
/// </remarks>
public readonly record struct OverlayTransform
{
    public OverlayTransform(PixelRect overlayBounds, double scale)
    {
        if (!(scale > 0) || !double.IsFinite(scale))
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The scale must be a positive number.");
        }

        OverlayBounds = overlayBounds;
        Scale = scale;
    }

    /// <summary>Bounds of the overlay in physical screen pixels.</summary>
    public PixelRect OverlayBounds { get; }

    /// <summary>Physical pixels per device-independent unit; 1.5 at 150 percent.</summary>
    public double Scale { get; }

    public PixelRect ToOverlay(PixelRect screen) => new(
        (screen.Left - OverlayBounds.Left) / Scale,
        (screen.Top - OverlayBounds.Top) / Scale,
        screen.Width / Scale,
        screen.Height / Scale);

    public PixelRect ToScreen(PixelRect overlay) => new(
        (overlay.Left * Scale) + OverlayBounds.Left,
        (overlay.Top * Scale) + OverlayBounds.Top,
        overlay.Width * Scale,
        overlay.Height * Scale);
}
