using System.Globalization;
using System.Windows;
using System.Windows.Media;
using BoldingText.Core.Layout;

namespace BoldingText.App.Overlay;

/// <summary>Measures and draws words with the same settings, so that both always agree.</summary>
internal sealed class WordRenderer(OverlayStyle style, double pixelsPerDip) : ITextMeasurer
{
    private readonly Typeface _typeface = new(
        style.FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    public double MeasureWidth(string word, int emphasisLength, double fontSize) =>
        Format(word, emphasisLength, fontSize).WidthIncludingTrailingWhitespace;

    public double MeasureLineHeight(double fontSize) => Format("x", 0, fontSize).Height;

    public void Draw(DrawingContext context, PlacedWord word, double fontSize)
    {
        context.DrawRectangle(style.Background, null, new Rect(word.Mask.Left, word.Mask.Top, word.Mask.Width, word.Mask.Height));

        context.PushTransform(new ScaleTransform(word.HorizontalScale, 1, word.Left, 0));
        context.DrawText(Format(word.Text, word.EmphasisLength, fontSize), new Point(word.Left, word.Top));
        context.Pop();
    }

    private FormattedText Format(string text, int emphasisLength, double fontSize)
    {
        var formatted = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            _typeface,
            fontSize,
            style.Foreground,
            pixelsPerDip);
        if (emphasisLength > 0)
        {
            formatted.SetFontWeight(style.EmphasisWeight, 0, emphasisLength);
        }

        return formatted;
    }
}
