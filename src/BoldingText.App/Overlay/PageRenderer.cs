using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BoldingText.Core.Formatting;
using BoldingText.Core.Imaging;
using BoldingText.Core.Layout;
using BoldingText.Core.Tracking;

namespace BoldingText.App.Overlay;

/// <summary>
/// Measures and draws the text of other programs in physical pixels. Runs on a worker thread, so that a full page does
/// not hold up the app.
/// </summary>
internal sealed class PageRenderer(FontWeight emphasisWeight) : IPageMeasurer
{
    private static readonly Lazy<Dictionary<string, FontFamily>> Families = new(FindFamilies);

    /// <summary>The finished drawings, for as long as somebody has the words.</summary>
    private static readonly ConditionalWeakTable<WordDrawing, Drawing> Finished = [];

    private readonly Dictionary<Rgb, Brush> _brushes = [];

    public bool HasFont(string name) => Families.Value.ContainsKey(name);

    public double GetLineHeight(TextFont font) => Format("x", [], font, Brushes.Black).Height;

    public TextMetrics Measure(string text, IReadOnlyList<EmphasizedWord> words, TextFont font)
    {
        var formatted = Format(text, words, font, Brushes.Black);
        var bottom = formatted.Height + formatted.OverhangAfter - formatted.Baseline;
        return new TextMetrics(
            formatted.WidthIncludingTrailingWhitespace,
            formatted.OverhangLeading,
            formatted.Width - formatted.OverhangTrailing,
            bottom - formatted.Extent,
            bottom);
    }

    /// <summary>The finished drawing of a word, usable on any thread.</summary>
    public static Drawing? Find(WordDrawing word) => Finished.TryGetValue(word, out var drawing) ? drawing : null;

    /// <summary>Draws the words, each for itself, in the pixels of their window.</summary>
    public void Draw(IEnumerable<ShownWord> words)
    {
        foreach (var word in words)
        {
            Finished.AddOrUpdate(word.Drawing, Draw(word.Drawing));
        }
    }

    private DrawingGroup Draw(WordDrawing word)
    {
        var drawing = new DrawingGroup();

        // Patches lie exactly on whole pixels; blending would only blur them.
        RenderOptions.SetBitmapScalingMode(drawing, BitmapScalingMode.NearestNeighbor);
        using (var context = drawing.Open())
        {
            if (word.Chunk is { } chunk)
            {
                var mask = chunk.Mask;
                context.DrawRectangle(
                    GetBrush(chunk.Background), null, new Rect(mask.Left, mask.Top, mask.Width, mask.Height));

                var text = Format(chunk.Text, chunk.Words, chunk.Font, GetBrush(chunk.Foreground));
                context.PushTransform(new ScaleTransform(chunk.HorizontalScale, 1, chunk.Left, 0));
                context.DrawText(text, new Point(chunk.Left, chunk.Baseline - text.Baseline));
                context.Pop();
            }

            foreach (var (area, pixels) in word.Patches)
            {
                var image = BitmapSource.Create(
                    (int)area.Width, (int)area.Height, 96, 96, PixelFormats.Pbgra32, null, pixels, (int)area.Width * 4);
                image.Freeze();
                context.DrawImage(image, new Rect(area.Left, area.Top, area.Width, area.Height));
            }
        }

        drawing.Freeze();
        return drawing;
    }

    private static Dictionary<string, FontFamily> FindFamilies()
    {
        var families = new Dictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase);
        foreach (var family in Fonts.SystemFontFamilies)
        {
            families.TryAdd(family.Source, family);
            foreach (var name in family.FamilyNames.Values)
            {
                families.TryAdd(name, family);
            }
        }

        return families;
    }

    private Brush GetBrush(Rgb color)
    {
        if (!_brushes.TryGetValue(color, out var brush))
        {
            brush = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B));
            brush.Freeze();
            _brushes[color] = brush;
        }

        return brush;
    }

    private FormattedText Format(string text, IReadOnlyList<EmphasizedWord> words, TextFont font, Brush brush)
    {
        var typeface = new Typeface(
            Families.Value[font.Name],
            font.IsItalic ? FontStyles.Italic : FontStyles.Normal,
            FontWeight.FromOpenTypeWeight(Math.Clamp(font.Weight, 1, 999)),
            FontStretches.Normal);
        var formatted = new FormattedText(
            text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, font.Size, brush, pixelsPerDip: 1);
        foreach (var word in words)
        {
            formatted.SetFontWeight(emphasisWeight, word.Start, word.EmphasisLength);
        }

        return formatted;
    }
}
