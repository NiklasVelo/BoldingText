using BoldingText.Core.Geometry;

namespace BoldingText.Core.Capture;

/// <summary>Finds the place of a line among the rectangles a program reports for it.</summary>
/// <remarks>
/// Browsers let a line begin at the end of the one before. They report that end too, as a rectangle one pixel wide, and
/// leave out whatever is not in view. So a line out of view can come with nothing but this remnant of its neighbour.
/// </remarks>
public static class LinePlace
{
    /// <summary>Letters are wider than this share of the line height, even narrow ones and with small rounding.</summary>
    private const double NarrowestLetter = 0.1;

    /// <summary>One rectangle around all pieces of the line; empty if its place is not clear.</summary>
    public static PixelRect Find(IReadOnlyList<PixelRect> pieces)
    {
        ArgumentNullException.ThrowIfNull(pieces);
        var rows = new List<PixelRect>();
        foreach (var piece in pieces.Where(piece => !piece.IsEmpty))
        {
            var row = rows.FindIndex(other => AreSideBySide(other, piece));
            if (row < 0)
            {
                rows.Add(piece);
            }
            else
            {
                rows[row] = Around(rows[row], piece);
            }
        }

        if (rows.Count == 0)
        {
            return default;
        }

        // The others may be remnants, not wider than a space. If there is more, the text spreads over several lines.
        var widest = rows.MaxBy(row => row.Width);
        return rows.TrueForAll(row => row == widest || row.Width <= row.Height / 3) ? widest : default;
    }

    /// <summary>Whether a text of this length can stand there. If not, the rectangle is only a remnant.</summary>
    public static bool HasRoomFor(string text, PixelRect place)
    {
        ArgumentNullException.ThrowIfNull(text);
        return place.Width >= text.AsSpan().Trim().Length * place.Height * NarrowestLetter;
    }

    private static bool AreSideBySide(PixelRect first, PixelRect second) =>
        Math.Min(first.Bottom, second.Bottom) - Math.Max(first.Top, second.Top)
            >= Math.Min(first.Height, second.Height) / 2;

    private static PixelRect Around(PixelRect first, PixelRect second)
    {
        var (left, top) = (Math.Min(first.Left, second.Left), Math.Min(first.Top, second.Top));
        return new PixelRect(
            left, top, Math.Max(first.Right, second.Right) - left, Math.Max(first.Bottom, second.Bottom) - top);
    }
}
