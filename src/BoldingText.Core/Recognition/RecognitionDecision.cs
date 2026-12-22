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

    /// <summary>There is text, but none of it could be found on the screen.</summary>
    NotMatched,

    /// <summary>The program was too slow, went away or gave no proper answers.</summary>
    Failed,
}

/// <summary>Decides when text recognition takes over from asking the program.</summary>
public static class RecognitionDecision
{
    /// <summary>Time for a window that has just been opened to say more.</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(0.5);

    /// <summary>Browsers prepare their pages only when a program asks. Until then they look as if they had no text.</summary>
    public static readonly TimeSpan BrowserDelay = TimeSpan.FromSeconds(6);

    /// <summary>Until then, input fields do not count as text in a browser: only its address bar can be found.</summary>
    public static readonly TimeSpan BrowserFieldDelay = TimeSpan.FromSeconds(2);

    /// <param name="outcome">What asking the program has led to.</param>
    /// <param name="missingFor">For how long the program has not shared any text that could be used.</param>
    /// <param name="windowClass">The class of the window.</param>
    public static bool ShouldRecognize(TextSearchOutcome outcome, TimeSpan missingFor, string windowClass) =>
        outcome != TextSearchOutcome.Found
        && missingFor >= (PreparesLate(windowClass) ? BrowserDelay : Delay);

    /// <summary>Chromium, and with it many programs that are made of web pages, and Firefox.</summary>
    public static bool PreparesLate(string windowClass)
    {
        ArgumentNullException.ThrowIfNull(windowClass);
        return windowClass.StartsWith("Chrome_WidgetWin", StringComparison.Ordinal)
            || windowClass.StartsWith("Mozilla", StringComparison.Ordinal);
    }
}
