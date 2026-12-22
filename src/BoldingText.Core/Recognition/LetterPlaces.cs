using System.Globalization;
using BoldingText.Core.Imaging;
using BoldingText.Core.Text;

namespace BoldingText.Core.Recognition;

/// <summary>
/// Finds out where the letters of a recognised word begin and end. Recognition gives only the place of whole words.
/// </summary>
/// <remarks>
/// In many fonts there is an empty column between most letters. If there are as many separate pieces as letters, their
/// edges are the answer. If not, because letters touch, the place is estimated from usual widths and moved to the
/// nearest column with little ink.
/// </remarks>
public sealed class LetterPlaces
{
    private const string Narrow = "iljtfrI.,:;'’!|()[]-";
    private const string Wide = "mwMW";

    private readonly string _text;
    private readonly int _left;
    private readonly int[] _ink;
    private readonly int _height;
    private readonly List<(int Start, int End)> _pieces = [];
    private readonly double[] _widths;

    /// <param name="text">The recognised word with its punctuation.</param>
    /// <param name="area">The place of its ink, exact to the pixel on the left and right.</param>
    /// <param name="isInk">Whether a pixel belongs to a letter.</param>
    public LetterPlaces(string text, PixelArea area, Func<int, int, bool> isInk)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(isInk);
        (_text, _left, _height) = (text, area.Left, area.Height);
        _ink = new int[area.Width];
        for (var x = 0; x < _ink.Length; x++)
        {
            for (var y = area.Top; y < area.Bottom; y++)
            {
                _ink[x] += isInk(area.Left + x, y) ? 1 : 0;
            }
        }

        var start = -1;
        for (var x = 0; x <= _ink.Length; x++)
        {
            var hasInk = x < _ink.Length && _ink[x] > 0;
            if (hasInk && start < 0)
            {
                start = x;
            }
            else if (!hasInk && start >= 0)
            {
                _pieces.Add((start, x));
                start = -1;
            }
        }

        // Added up, so that the width of any beginning can be read off.
        _widths = new double[TextUnits.CountUserCharacters(text) + 1];
        var (position, count) = (0, 0);
        while (position < text.Length)
        {
            var length = StringInfo.GetNextTextElementLength(text.AsSpan(position));
            _widths[count + 1] = _widths[count] + EstimateWidth(text[position]);
            position += length;
            count++;
        }
    }

    /// <summary>The columns from a letter to the end of another, right exclusive.</summary>
    /// <param name="start">Position of the first letter in the text.</param>
    /// <param name="end">Position behind the last letter.</param>
    public (int Left, int Right) Find(int start, int end)
    {
        var first = TextUnits.CountUserCharacters(_text.AsSpan(0, start));
        var last = TextUnits.CountUserCharacters(_text.AsSpan(0, end));
        if (_pieces.Count == _widths.Length - 1)
        {
            return (_left + _pieces[first].Start, _left + _pieces[last - 1].End);
        }

        return (_left + FindBorder(first), _left + FindBorder(last));
    }

    private static double EstimateWidth(char letter) =>
        Narrow.Contains(letter, StringComparison.Ordinal) ? 0.5
        : Wide.Contains(letter, StringComparison.Ordinal) ? 1.5
        : char.IsUpper(letter) ? 1.2
        : 1;

    private int FindBorder(int letters)
    {
        if (letters == 0 || letters == _widths.Length - 1)
        {
            return letters == 0 ? 0 : _ink.Length;
        }

        var average = _ink.Length / _widths[^1];
        var expected = _widths[letters] * average;
        var (best, lowest) = ((int)Math.Round(expected), double.MaxValue);
        for (var x = Math.Max(1, (int)(expected - (average * 0.6))); x <= Math.Min(_ink.Length - 1, expected + (average * 0.6)); x++)
        {
            var cost = ((double)_ink[x] / _height) + (0.5 * Math.Abs(x - expected) / average);
            if (cost < lowest)
            {
                (best, lowest) = (x, cost);
            }
        }

        return best;
    }
}
