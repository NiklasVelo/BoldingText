namespace BoldingText.Core.Formatting;

/// <summary>How much of each word is emphasised.</summary>
public sealed record EmphasisOptions
{
    public const int MinimumPercent = 10;
    public const int MaximumPercent = 100;
    public const int DefaultPercent = 40;

    public static EmphasisOptions Default { get; } = new();

    /// <summary>
    /// Share of a word's characters to emphasise, rounded up. Values outside
    /// <see cref="MinimumPercent"/> to <see cref="MaximumPercent"/> are clamped.
    /// </summary>
    public int Percent
    {
        get;
        init => field = Math.Clamp(value, MinimumPercent, MaximumPercent);
    } = DefaultPercent;

    /// <summary>
    /// Number of characters to emphasise in a word of <paramref name="length"/> characters: at least one,
    /// and below 100 percent never the whole word unless it has only one character.
    /// </summary>
    public int CountFor(int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);

        if (Percent == MaximumPercent || length == 1)
        {
            return length;
        }

        var rounded = (int)((((long)length * Percent) + 99) / 100);
        return Math.Clamp(rounded, 1, length - 1);
    }
}
