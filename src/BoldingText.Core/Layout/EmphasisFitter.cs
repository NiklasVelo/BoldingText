using BoldingText.Core.Formatting;

namespace BoldingText.Core.Layout;

/// <summary>
/// Shortens the emphasis of a text that would become too wide. Bold letters are wider, in some fonts by a third and more.
/// Without this, a longer or bolder emphasis could lead to fewer emphasised words.
/// </summary>
public static class EmphasisFitter
{
    /// <summary>Words that would have to be narrower than this stay as they are in the original.</summary>
    public const double MinimumHorizontalScale = 0.7;

    private const int StepPercent = 5;

    /// <param name="text">A word, or several with their punctuation.</param>
    /// <param name="words">The wanted emphasis, as found by <see cref="WordEmphasizer"/>.</param>
    /// <param name="fits">Whether the text with this emphasis fits into its place.</param>
    /// <returns>The wanted emphasis or the longest shorter one that fits; null if none does.</returns>
    public static IReadOnlyList<EmphasizedWord>? FindLongest(
        string text, IReadOnlyList<EmphasizedWord> words, Func<IReadOnlyList<EmphasizedWord>, bool> fits)
    {
        ArgumentNullException.ThrowIfNull(words);
        ArgumentNullException.ThrowIfNull(fits);
        if (fits(words))
        {
            return words;
        }

        var last = words;
        for (var percent = EmphasisOptions.MaximumPercent - StepPercent;
            percent >= EmphasisOptions.MinimumPercent;
            percent -= StepPercent)
        {
            var shorter = WordEmphasizer.Analyze(text, new EmphasisOptions { Percent = percent });

            // Shorter than wanted, and not the same as in the step before.
            if (Sum(shorter) < Sum(last))
            {
                if (fits(shorter))
                {
                    return shorter;
                }

                last = shorter;
            }
        }

        return null;

        static int Sum(IReadOnlyList<EmphasizedWord> words) => words.Sum(word => word.EmphasisLength);
    }
}
