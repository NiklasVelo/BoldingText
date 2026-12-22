using BoldingText.Core.Capture;
using BoldingText.Core.Formatting;
using BoldingText.Core.Geometry;

namespace BoldingText.Core.Layout;

/// <summary>Measures text in device-independent units with the font the overlay draws with.</summary>
public interface ITextMeasurer
{
    /// <summary>Width of a word whose first <paramref name="emphasisLength"/> UTF-16 units are emphasised.</summary>
    double MeasureWidth(string word, int emphasisLength, double fontSize);

    double MeasureLineHeight(double fontSize);
}

/// <summary>A word to draw, in device-independent units relative to the overlay.</summary>
/// <param name="Mask">Area to fill with the background colour first; it hides the original word.</param>
/// <param name="Left">Left edge of the text.</param>
/// <param name="Top">Top edge of the text line.</param>
/// <param name="HorizontalScale">At most 1; narrows the text so that it fits the original width.</param>
public sealed record PlacedWord(
    string Text,
    int EmphasisLength,
    PixelRect Mask,
    double Left,
    double Top,
    double HorizontalScale)
{
    /// <summary>Leaves out the text so that it cannot end up in a log or an error message.</summary>
    public override string ToString() => $"{nameof(PlacedWord)} ({Text.Length} characters)";
}

/// <summary>Everything the overlay needs for drawing.</summary>
public sealed record OverlayScene(PixelRect ScreenBounds, double FontSize, IReadOnlyList<PlacedWord> Words)
{
    public override string ToString() => $"{nameof(OverlayScene)} ({Words.Count} words)";
}

/// <summary>Places captured words so that each one covers exactly its original.</summary>
public static class OverlayLayout
{
    /// <summary>Words that would have to be narrower than this stay as they are in the original.</summary>
    public const double MinimumHorizontalScale = 0.7;

    /// <summary>
    /// Words whose area is lower than this share of a line are cut off at the edge of the view. Where their text line
    /// starts is unknown, so they stay as they are.
    /// </summary>
    public const double MinimumVisibleHeight = 0.9;

    /// <param name="snapshot">The captured words.</param>
    /// <param name="fontSize">Font size of the original in device-independent units.</param>
    /// <param name="targetScale">Scale of the monitor the original is drawn for.</param>
    /// <param name="overlayScale">Scale the overlay is drawn with; briefly different while changing monitors.</param>
    /// <param name="measurer">Measures with the overlay's font.</param>
    public static OverlayScene Arrange(
        TextSnapshot snapshot,
        double fontSize,
        double targetScale,
        double overlayScale,
        ITextMeasurer measurer)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(measurer);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fontSize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(targetScale);

        // Whole pixels, because a window cannot start at a fraction of one.
        var bounds = snapshot.State.Bounds.Round();
        var transform = new OverlayTransform(bounds, overlayScale);
        var overlayFontSize = fontSize * targetScale / overlayScale;
        var lineHeight = measurer.MeasureLineHeight(overlayFontSize);

        var placed = new List<PlacedWord>(snapshot.Words.Count);
        foreach (var word in snapshot.Words)
        {
            var area = transform.ToOverlay(word.Bounds);
            if (area.Height < lineHeight * MinimumVisibleHeight)
            {
                continue;
            }

            var mask = word.Bounds.Round().Intersect(bounds);
            var emphasis = EmphasisFitter.FindLongest(
                word.Text,
                [new EmphasizedWord(0, word.Text.Length, word.EmphasisLength)],
                wanted => wanted.Count == 1
                    && measurer.MeasureWidth(word.Text, wanted[0].EmphasisLength, overlayFontSize) is > 0 and var width
                    && area.Width >= width * MinimumHorizontalScale)?[0].EmphasisLength;
            if (emphasis is not { } length || mask.IsEmpty)
            {
                continue;
            }

            var scale = Math.Min(1, area.Width / measurer.MeasureWidth(word.Text, length, overlayFontSize));
            placed.Add(new PlacedWord(
                word.Text,
                length,
                transform.ToOverlay(mask),
                area.Left,
                area.Top + ((area.Height - lineHeight) / 2),
                scale));
        }

        return new OverlayScene(bounds, overlayFontSize, placed);
    }
}
