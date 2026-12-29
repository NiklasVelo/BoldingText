using System.Runtime.InteropServices;
using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;

namespace BoldingText.Core.Tracking;

/// <param name="Resting">Around everything that is new and has come to rest; empty if there is nothing.</param>
/// <param name="IsMoving">Whether there is something new that still changes.</param>
public readonly record struct UnreadContent(PixelRect Resting, bool IsMoving);

/// <summary>
/// Remembers which content of a window has been read, in small squares. So reading starts only when there is something new,
/// and text recognition needs to see only that part. Holds numbers, no pictures.
/// </summary>
/// <remarks>
/// Each square remembers several contents. A blinking text cursor or a button that lights up below the mouse goes back and
/// forth between the same few, and is read only once for each.
/// </remarks>
public sealed class ChangeMap
{
    private const int Side = 16;
    private const int Remembered = 4;

    /// <summary>Pictures of a window that is being scrolled or typed in follow each other faster.</summary>
    private static readonly TimeSpan RestTime = TimeSpan.FromMilliseconds(100);

    private PixelRect _bounds;
    private int _columns;
    private ulong[] _now = [];
    private TimeSpan[] _since = [];
    private ulong[] _read = [];
    private byte[] _oldest = [];

    /// <summary>Takes note of what the window looks like now. Another size makes everything new.</summary>
    /// <returns>Which share of the squares has another content than before, from 0 to 1.</returns>
    public double Look(ScreenImage image, TimeSpan time)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.Bounds != _bounds)
        {
            _bounds = image.Bounds;
            _columns = (image.Width + Side - 1) / Side;
            var count = _columns * ((image.Height + Side - 1) / Side);
            (_now, _since) = (new ulong[count], new TimeSpan[count]);
            (_read, _oldest) = (new ulong[count * Remembered], new byte[count]);
        }

        var changed = 0;
        for (var i = 0; i < _now.Length; i++)
        {
            var content = Measure(image, i);
            if (content != _now[i])
            {
                (_now[i], _since[i]) = (content, time);
                changed++;
            }
        }

        return (double)changed / _now.Length;
    }

    /// <summary>
    /// Takes note that everything in a picture has been read. It may be older than the last look and show only a part.
    /// </summary>
    public void MarkRead(ScreenImage picture, PixelRect area)
    {
        ArgumentNullException.ThrowIfNull(picture);
        foreach (var i in FindSquares(area))
        {
            if (picture.Bounds.Contains(GetSquare(i)))
            {
                var content = Measure(picture, i);
                var known = _read.AsSpan(i * Remembered, Remembered);
                if (!known.Contains(content))
                {
                    known[_oldest[i]] = content;
                    _oldest[i] = (byte)((_oldest[i] + 1) % Remembered);
                }
            }
        }
    }

    /// <summary>Has an area read again, because emphasis there is gone.</summary>
    public void Forget(PixelRect area)
    {
        foreach (var i in FindSquares(area))
        {
            _read.AsSpan(i * Remembered, Remembered).Clear();
        }
    }

    /// <param name="time">The current time.</param>
    /// <param name="area">The only part that matters.</param>
    /// <param name="covered">What other windows cover. It counts once it can be seen.</param>
    public UnreadContent FindUnread(TimeSpan time, PixelRect area, IReadOnlyList<PixelRect> covered)
    {
        ArgumentNullException.ThrowIfNull(covered);
        var (left, top, right, bottom, isMoving) = (double.MaxValue, double.MaxValue, 0.0, 0.0, false);
        foreach (var i in FindSquares(area))
        {
            var square = GetSquare(i);
            if (_read.AsSpan(i * Remembered, Remembered).Contains(_now[i])
                || covered.Any(window => !window.Intersect(square).IsEmpty))
            {
                continue;
            }

            if (time - _since[i] < RestTime)
            {
                isMoving = true;
                continue;
            }

            (left, top) = (Math.Min(left, square.Left), Math.Min(top, square.Top));
            (right, bottom) = (Math.Max(right, square.Right), Math.Max(bottom, square.Bottom));
        }

        return new UnreadContent(right > left ? new PixelRect(left, top, right - left, bottom - top) : default, isMoving);
    }

    private IEnumerable<int> FindSquares(PixelRect area)
    {
        var part = area.Intersect(_bounds);
        if (part.IsEmpty)
        {
            yield break;
        }

        for (var y = (int)(part.Top - _bounds.Top) / Side; y * Side < part.Bottom - _bounds.Top; y++)
        {
            for (var x = (int)(part.Left - _bounds.Left) / Side; x * Side < part.Right - _bounds.Left; x++)
            {
                yield return (y * _columns) + x;
            }
        }
    }

    private PixelRect GetSquare(int index) => new PixelRect(
        _bounds.Left + (index % _columns * Side), _bounds.Top + (index / _columns * Side), Side, Side).Intersect(_bounds);

    /// <summary>A number that is practically never the same for different contents, and never 0.</summary>
    private ulong Measure(ScreenImage image, int index)
    {
        const ulong factor = 0x9E3779B97F4A7C15;
        var square = GetSquare(index);
        var (left, top, width) = ((int)square.Left, (int)square.Top, (int)square.Width);
        var sum = factor;
        for (var y = top; y < top + (int)square.Height; y++)
        {
            // The fourth byte of a pixel has no meaning, and Windows does not always set it.
            foreach (var pixel in MemoryMarshal.Cast<byte, uint>(image.GetRow(left, y, width)))
            {
                sum = (ulong.RotateLeft(sum, 5) ^ (pixel & 0xFFFFFF)) * factor;
            }
        }

        return sum | 1;
    }
}
