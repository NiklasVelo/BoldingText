using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;

namespace BoldingText.Core.Recognition;

public enum PictureChange
{
    None,

    /// <summary>Something has changed and come to rest, but not at the emphasised lines. Text may have been added.</summary>
    Elsewhere,

    /// <summary>The emphasised lines look different: scrolled, edited or gone.</summary>
    AtText,
}

/// <summary>
/// Notices changes in a window that does not report any, by comparing it with the picture the words were found in.
/// The overlay is in the way only where letters were redrawn; those pixels do not count.
/// </summary>
public sealed class PictureWatch
{
    /// <summary>Smaller differences in a colour channel do not count, such as rounding while drawing.</summary>
    private const int Tolerance = 40;

    /// <summary>Fewer pixels are not a letter.</summary>
    private const int MinimumPixels = 12;

    private readonly ScreenImage _image;
    private readonly IReadOnlyList<PixelRect> _protected;
    private readonly Place[] _places;
    private ScreenImage? _previous;

    /// <param name="image">The screen without the overlay.</param>
    /// <param name="lines">The lines with emphasised words.</param>
    /// <param name="redrawn">Where the overlay draws.</param>
    /// <param name="map">Protected areas are erased and never compared.</param>
    /// <param name="ignored">Areas that change by themselves, such as the text cursor.</param>
    public PictureWatch(
        ScreenImage image,
        IEnumerable<PixelRect> lines,
        IEnumerable<PixelRect> redrawn,
        SurfaceMap map,
        IEnumerable<PixelRect> ignored)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(redrawn);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(ignored);
        (_image, _protected) = (image, map.Protected);
        _places = new Place[image.Width * image.Height];
        foreach (var line in lines)
        {
            Mark(line.Grow(line.Height / 4), Place.Text);
        }

        foreach (var area in redrawn.Select(area => area.Grow(1)).Concat(_protected).Concat(ignored))
        {
            Mark(area, Place.Ignored);
        }

        Erase(image);
    }

    private enum Place : byte
    {
        Elsewhere,
        Text,
        Ignored,
    }

    public PixelRect Bounds => _image.Bounds;

    /// <param name="now">The same part of the screen now. Protected areas are erased from it.</param>
    /// <param name="covered">Areas covered by other windows now.</param>
    public PictureChange Compare(ScreenImage now, IReadOnlyList<PixelRect> covered)
    {
        ArgumentNullException.ThrowIfNull(now);
        ArgumentNullException.ThrowIfNull(covered);
        if (now.Bounds != _image.Bounds)
        {
            return PictureChange.AtText;
        }

        Erase(now);
        var (atText, elsewhere, moving) = (0, 0, 0);
        for (var y = now.Top; y < now.Top + now.Height; y++)
        {
            for (var x = now.Left; x < now.Left + now.Width; x++)
            {
                var place = _places[((y - now.Top) * now.Width) + x - now.Left];
                if (place == Place.Ignored || now[x, y].DistanceTo(_image[x, y]) <= Tolerance || IsCovered(x, y))
                {
                    continue;
                }

                if (place == Place.Text)
                {
                    atText++;
                }
                else
                {
                    elsewhere++;
                    moving += _previous is null || now[x, y].DistanceTo(_previous[x, y]) > Tolerance ? 1 : 0;
                }
            }
        }

        _previous = now;
        return atText >= MinimumPixels ? PictureChange.AtText
            : elsewhere >= MinimumPixels && moving < MinimumPixels ? PictureChange.Elsewhere
            : PictureChange.None;

        bool IsCovered(int x, int y)
        {
            foreach (var area in covered)
            {
                // With the shadow around the window.
                if (area.Grow(16).Contains(new PixelRect(x, y, 1, 1)))
                {
                    return true;
                }
            }

            return false;
        }
    }

    private void Erase(ScreenImage image)
    {
        foreach (var area in _protected)
        {
            image.Blank(area);
        }
    }

    private void Mark(PixelRect area, Place place)
    {
        var part = PixelArea.Around(area, _image);
        for (var y = part.Top; y < part.Bottom; y++)
        {
            Array.Fill(_places, place, ((y - _image.Top) * _image.Width) + part.Left - _image.Left, part.Width);
        }
    }
}
