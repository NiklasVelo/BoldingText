namespace BoldingText.Core.Geometry;

/// <summary>
/// A rectangle whose unit depends on the context: physical screen pixels while capturing,
/// device-independent units (1/96 inch) relative to the overlay after layout.
/// </summary>
public readonly record struct PixelRect(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;

    public double Bottom => Top + Height;

    public bool IsEmpty => !(Width > 0 && Height > 0) || !double.IsFinite(Left + Top + Width + Height);

    public PixelRect Offset(double x, double y) => this with { Left = Left + x, Top = Top + y };

    public PixelRect Intersect(PixelRect other)
    {
        var left = Math.Max(Left, other.Left);
        var top = Math.Max(Top, other.Top);
        var right = Math.Min(Right, other.Right);
        var bottom = Math.Min(Bottom, other.Bottom);
        return right > left && bottom > top ? new PixelRect(left, top, right - left, bottom - top) : default;
    }

    /// <summary>Moves every edge outwards, or inwards if the number is negative.</summary>
    public PixelRect Grow(double by) => new(Left - by, Top - by, Width + (2 * by), Height + (2 * by));

    /// <summary>Whether the other rectangle lies completely inside this one.</summary>
    public bool Contains(PixelRect other) =>
        other.Left >= Left && other.Top >= Top && other.Right <= Right && other.Bottom <= Bottom;

    /// <summary>The same rectangle with every edge on a whole pixel.</summary>
    public PixelRect Round()
    {
        var left = Math.Round(Left, MidpointRounding.AwayFromZero);
        var top = Math.Round(Top, MidpointRounding.AwayFromZero);
        var right = Math.Round(Right, MidpointRounding.AwayFromZero);
        var bottom = Math.Round(Bottom, MidpointRounding.AwayFromZero);
        return new PixelRect(left, top, right - left, bottom - top);
    }

    /// <summary>Whether all edges are within <paramref name="tolerance"/> of the other rectangle's edges.</summary>
    public bool IsCloseTo(PixelRect other, double tolerance = 0.5) =>
        Math.Abs(Left - other.Left) <= tolerance
        && Math.Abs(Top - other.Top) <= tolerance
        && HasSameSizeAs(other, tolerance);

    public bool HasSameSizeAs(PixelRect other, double tolerance = 0.5) =>
        Math.Abs(Width - other.Width) <= tolerance && Math.Abs(Height - other.Height) <= tolerance;
}
