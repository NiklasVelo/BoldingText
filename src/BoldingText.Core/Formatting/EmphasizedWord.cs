namespace BoldingText.Core.Formatting;

/// <summary>
/// A word and its emphasised beginning, as UTF-16 positions in the analysed text. The text itself is never changed.
/// </summary>
/// <param name="Start">Index of the first character of the word; the emphasis starts here too.</param>
/// <param name="Length">Length of the whole word.</param>
/// <param name="EmphasisLength">Length of the emphasised beginning.</param>
public readonly record struct EmphasizedWord(int Start, int Length, int EmphasisLength);
