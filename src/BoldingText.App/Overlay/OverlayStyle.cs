using System.Windows;
using System.Windows.Media;

namespace BoldingText.App.Overlay;

/// <summary>
/// Look of the original text, which the overlay has to match. The test window supplies it.
/// For other programs, <see cref="BoldingText.Core.Layout.PageLayout"/> finds it out.
/// </summary>
internal sealed record OverlayStyle(
    FontFamily FontFamily,
    double FontSize,
    FontWeight EmphasisWeight,
    Brush Foreground,
    Brush Background);
