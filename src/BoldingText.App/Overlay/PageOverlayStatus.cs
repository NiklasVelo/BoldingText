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

    /// <summary>Text recognition would be needed, but Windows has no language for it.</summary>
    NoLanguage,

    /// <summary>Asking what the window shows has failed or was not possible, so a password cannot be ruled out.</summary>
    Unclear,

    /// <summary>The window says nothing about what it shows. It can be read only in an area the user selects.</summary>
    Silent,

    /// <summary>The same, and there is an area. The user is being told what that means; nothing has been read yet.</summary>
    AreaHint,

    /// <summary>The area the user has chosen holds no text of this window.</summary>
    NothingInRegion,

    NoWindow,
}

internal static class PageOverlayMessages
{
    public static string For(PageOverlayStatus status, AppSettings settings) => status switch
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
        PageOverlayStatus.NoLanguage =>
            "No readable text found in this window. BoldingText could recognise it from the picture, but Windows has no "
            + "language pack with text recognition. You can add one in the Windows settings under \"Language\".",
        PageOverlayStatus.Unclear =>
            "BoldingText could not find out what this window shows, so a password cannot be ruled out. Nothing is "
            + "emphasised here.",
        PageOverlayStatus.Silent =>
            "This window does not say what it shows, so a password cannot be ruled out. Only an area you select yourself is "
            + $"emphasised here: press {settings.RegionShortcut}.",
        PageOverlayStatus.AreaHint =>
            "Password fields cannot be recognised in this window. A password you can see in the selected area would be read, "
            + $"too, but only on this PC. {settings.RegionShortcut} lifts the area.",
        PageOverlayStatus.NothingInRegion => "There is no text of this window in the selected area.",
        PageOverlayStatus.WindowClosed => "The window was closed.",
        PageOverlayStatus.NoWindow => "There is no window in front. Click into one and try again.",
        _ => $"Off. Press {settings.Shortcut} in another program.",
    };
}
