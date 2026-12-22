using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using BoldingText.Core.Capture;
using BoldingText.Core.Geometry;
using BoldingText.Core.Text;

namespace BoldingText.App.Automation;

/// <summary>
/// Reads an element through UI Automation. Never use it on a UI thread: a request to a window of the same thread
/// would wait for itself.
/// </summary>
internal sealed class UiaTextTarget(AutomationElement element) : ITextTarget
{
    /// <summary>Protects against providers whose lines never end.</summary>
    private const int MaximumLines = 1000;

    public AutomationElement Element { get; } = element;

    // Without the second argument, a provider that does not know the property would count as "no password".
    public bool? IsPassword =>
        Element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, ignoreDefaultValue: true) as bool?;

    public PixelRect GetBounds() => ToPixelRect(Element.Current.BoundingRectangle);

    public VisibleText? GetVisibleText()
    {
        var ranges = GetVisibleRanges();
        var anchor = ranges.SelectMany(range => range.GetBoundingRectangles()).Select(ToPixelRect).FirstOrDefault();
        return anchor.IsEmpty
            ? null
            : new VisibleText(string.Join('\n', ranges.Select(range => range.GetText(-1))), anchor);
    }

    public IEnumerable<ITextLine> GetVisibleLines()
    {
        var count = 0;
        foreach (var visible in GetVisibleRanges())
        {
            var line = visible.Clone();
            line.MoveEndpointByRange(TextPatternRangeEndpoint.End, line, TextPatternRangeEndpoint.Start);
            line.ExpandToEnclosingUnit(TextUnit.Line);

            while (count++ < MaximumLines
                && line.CompareEndpoints(TextPatternRangeEndpoint.Start, visible, TextPatternRangeEndpoint.End) < 0)
            {
                yield return new UiaTextLine(line.Clone());

                var previous = line.Clone();
                if (line.Move(TextUnit.Line, 1) == 0
                    || line.CompareEndpoints(TextPatternRangeEndpoint.Start, previous, TextPatternRangeEndpoint.Start) <= 0)
                {
                    break;
                }
            }
        }
    }

    private static PixelRect ToPixelRect(Rect rect) =>
        rect.IsEmpty ? default : new PixelRect(rect.Left, rect.Top, rect.Width, rect.Height);

    private TextPatternRange[] GetVisibleRanges() =>
        Element.TryGetCurrentPattern(TextPattern.Pattern, out var pattern)
            ? ((TextPattern)pattern).GetVisibleRanges()
            : [];

    private sealed class UiaTextLine(TextPatternRange line) : ITextLine
    {
        public string Text { get; } = line.GetText(-1);

        public IReadOnlyList<PixelRect> Locate(int start, int length)
        {
            var word = Text.Substring(start, length);

            // Providers disagree on what a "character" is: some count what the user sees, some UTF-16 units.
            // Try both and accept only a range that really contains the word.
            var range = Select(TextUnits.CountUserCharacters(Text.AsSpan(0, start)), TextUnits.CountUserCharacters(word));
            if (range.GetText(-1) != word)
            {
                range = Select(start, length);
                if (range.GetText(-1) != word)
                {
                    return [];
                }
            }

            return [.. range.GetBoundingRectangles().Select(ToPixelRect)];
        }

        private TextPatternRange Select(int start, int length)
        {
            var range = line.Clone();
            range.MoveEndpointByRange(TextPatternRangeEndpoint.End, range, TextPatternRangeEndpoint.Start);
            if (start > 0)
            {
                range.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, start);
                range.MoveEndpointByRange(TextPatternRangeEndpoint.End, range, TextPatternRangeEndpoint.Start);
            }

            range.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Character, length);
            return range;
        }
    }
}
