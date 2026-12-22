namespace BoldingText.Core.Recognition;

/// <summary>What asking the program for its text has led to.</summary>
public enum TextSearchOutcome
{
    /// <summary>The program shares its text.</summary>
    Found,

    /// <summary>The window has no element with text.</summary>
    NoElement,

    /// <summary>There is such an element, but it says that it holds no text, such as the page of a scanned document.</summary>
    Empty,

    /// <summary>The element is or could be a password field.</summary>
    Refused,

    /// <summary>The program was too slow, went away or gave no proper answers.</summary>
    Failed,
}

/// <summary>Decides when text recognition takes over from asking the program.</summary>
public static class RecognitionDecision
{
    /// <summary>Input fields are accepted as text after two seconds; they come first.</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(2.5);

    /// <summary>Browsers prepare their pages only when a program asks. Until then they look as if they had no text.</summary>
    public static readonly TimeSpan BrowserDelay = TimeSpan.FromSeconds(6);

    /// <summary>A window with fewer words, such as one with a single button, is nothing to read.</summary>
    public const int MinimumWords = 5;

    /// <param name="outcome">What asking the program has led to.</param>
    /// <param name="missingFor">For how long the program has not shared any text.</param>
    /// <param name="windowClass">The class of the window.</param>
    public static bool ShouldRecognize(TextSearchOutcome outcome, TimeSpan missingFor, string windowClass) =>
        outcome is TextSearchOutcome.NoElement or TextSearchOutcome.Empty && IsDue(missingFor, windowClass);

    /// <summary>Whether the program had enough time to share its text.</summary>
    public static bool IsDue(TimeSpan missingFor, string windowClass) =>
        missingFor >= (PreparesLate(windowClass) ? BrowserDelay : Delay);

    /// <summary>Chromium, and with it many programs that are made of web pages, and Firefox.</summary>
    internal static bool PreparesLate(string windowClass)
    {
        ArgumentNullException.ThrowIfNull(windowClass);
        return windowClass.StartsWith("Chrome_WidgetWin", StringComparison.Ordinal)
            || windowClass.StartsWith("Mozilla", StringComparison.Ordinal);
    }
}
