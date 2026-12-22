namespace BoldingText.Core.Capture;

/// <summary>
/// Finds the look of every line with few questions: asks for all lines at once and halves only where the answer is
/// "differs". A page in one style takes a single question.
/// </summary>
public static class LookResolver
{
    /// <param name="count">Number of lines.</param>
    /// <param name="ask">Gets the first and the last index; returns null if the look differs between them.</param>
    /// <returns>One entry per line; null if the look differs within the line.</returns>
    public static IReadOnlyList<T?> Resolve<T>(int count, Func<int, int, T?> ask)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(ask);
        var looks = new T?[count];
        if (count > 0)
        {
            Fill(0, count - 1);
        }

        return looks;

        void Fill(int first, int last)
        {
            if (ask(first, last) is { } look)
            {
                Array.Fill(looks, look, first, last - first + 1);
            }
            else if (first < last)
            {
                var middle = first + ((last - first) / 2);
                Fill(first, middle);
                Fill(middle + 1, last);
            }
        }
    }
}
