using BoldingText.Core.Settings;

namespace BoldingText.App.Overlay;

internal enum PageOverlayStatus
{
    Off,

    /// <summary>Switched on, but there is no window yet.</summary>
    Waiting,

    Searching,
    Active,

    /// <summary>There is text, but no word of it could be redrawn safely.</summary>
    NothingMatched,

    NoText,
    PasswordField,
    TooSlow,
    NotResponding,
    KeepsChanging,
    WindowClosed,
    NoWindow,
}

internal static class PageOverlayMessages
{
    public static string For(PageOverlayStatus status, Shortcut shortcut) => status switch
    {
        PageOverlayStatus.Waiting => "On. Click into a window with text.",
        PageOverlayStatus.Searching => "Looking for text…",
        PageOverlayStatus.Active => "Emphasis is on.",
        PageOverlayStatus.NothingMatched =>
            "The text here stays as it is: its font or colours could not be matched safely.",
        PageOverlayStatus.NoText =>
            "No readable text found in this window. The program may not share its text, or it runs as administrator.",
        PageOverlayStatus.PasswordField => "Only a password field was found here. It is never read.",
        PageOverlayStatus.TooSlow => "This window has too much text to read it in time.",
        PageOverlayStatus.NotResponding => "The program does not answer.",
        PageOverlayStatus.KeepsChanging => "The text in this window keeps changing.",
        PageOverlayStatus.WindowClosed => "The window was closed.",
        PageOverlayStatus.NoWindow => "There is no window in front. Click into one and try again.",
        _ => $"Off. Press {shortcut} in another program.",
    };
}
