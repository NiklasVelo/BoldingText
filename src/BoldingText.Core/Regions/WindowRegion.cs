using BoldingText.Core.Geometry;

namespace BoldingText.Core.Regions;

/// <summary>A window for as long as it is open. Windows can give the number of a closed one to a new one.</summary>
public readonly record struct WindowId(nint Handle, uint Process);

/// <summary>
/// An area of the screen that counts for one window only. It stays in its place when the window moves, and is over when the
/// window closes.
/// </summary>
/// <param name="Window">The window it was drawn in.</param>
/// <param name="Bounds">The area in physical pixels.</param>
public sealed record WindowRegion(WindowId Window, PixelRect Bounds)
{
    /// <summary>The area if it counts for this window, else null.</summary>
    public PixelRect? For(WindowId? window) => window == Window ? Bounds : null;
}
