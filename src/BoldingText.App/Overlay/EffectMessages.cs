using BoldingText.Core.Settings;

namespace BoldingText.App.Overlay;

/// <summary>What the settings say about the effect. Nothing of this ever pops up.</summary>
internal static class EffectMessages
{
    public const string On = "Emphasis is on.";

    public const string NotSupported =
        "Your version of Windows is too old for this. BoldingText needs Windows 10 version 2004 or newer.";

    public const string NoWindow = On + " There is no window with text yet.";

    public const string Searching = On + " Looking for text in the window in front…";

    public const string NoText = On + " No text found in the window in front.";

    public const string NoLanguage = NoText
        + " BoldingText could recognise it from the picture, but Windows has no language pack with text recognition. You can "
        + "add one in the Windows settings under \"Language\".";

    public static string GetOff(AppSettings settings) =>
        $"Off. {settings.Shortcut} emphasises the text in all windows.";

    public static string GetWords(int shown, int total, int windows) =>
        $"{On} {shown} of {total} words in the window in front, {windows} {(windows == 1 ? "window" : "windows")} in all.";
}
