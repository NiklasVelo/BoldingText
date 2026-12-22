using System.Windows;
using System.Windows.Media;

namespace BoldingText.App.Overlay;

/// <summary>
/// Look of the original text, which the overlay has to match. In this prototype the test window supplies it;
/// for other programs it has to be found out.
/// </summary>
internal sealed record OverlayStyle(
    FontFamily FontFamily,
    double FontSize,
    FontWeight EmphasisWeight,
    Brush Foreground,
    Brush Background);
