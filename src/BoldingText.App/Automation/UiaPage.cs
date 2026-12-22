using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using BoldingText.App.Interop;
using BoldingText.Core.Capture;
using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;
using UiAutomation = System.Windows.Automation.Automation;

namespace BoldingText.App.Automation;

/// <summary>Reads the text element of another program's window through UI Automation. Never use it on a UI thread.</summary>
/// <remarks>
/// Classic edit controls get special treatment. .NET answers for them itself, and that code brings the control to the
/// front whenever a text range is moved or expanded. So for them, no range may ever be changed here. It also copies
/// the whole text for most requests, which is one more reason to ask only once.
/// <para>Browsers based on Chromium must not be asked for their visible text ranges. For each line of the whole page, seen
/// or not, they search the page from its beginning, and all their windows stand still meanwhile: ten seconds for a page
/// of 600 paragraphs, every time. Here, <see cref="VisibleTextWalk"/> finds the visible elements first.</para>
/// </remarks>
internal sealed class UiaPage(AutomationElement element, nint window) : IPageSource
{
    private readonly bool _isClassicEdit = element.Current is { ClassName: "Edit", FrameworkId: "Win32" };
    private readonly bool _isChromium = element.Current.FrameworkId == "Chrome";
    private TextPatternRange[] _marks = [];
    private IReadOnlyList<AutomationElement> _texts = [];

    /// <summary>The input fields among <see cref="_texts"/>. They can turn into password fields.</summary>
    private HashSet<AutomationElement> _textFields = [];

    /// <summary>Whether lines can be read again without looking for password fields first.</summary>
    private bool _hasNoFields;

    public AutomationElement Element { get; } = element;

    /// <summary>What was chosen and where it is now, for finding problems. Holds no text.</summary>
    public string Describe() => Describe(Element.Current);

    /// <summary>The times since they were last replaced.</summary>
    public RequestTimes Times { get; set; } = new();

    /// <summary>Checked between requests.</summary>
    public ReadBudget? Budget { get; set; }

    // Without the second argument, a provider that does not know the property would count as "no password".
    public bool? IsPassword =>
        Element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, ignoreDefaultValue: true) as bool?;

    private TextPattern Pattern => (TextPattern)Element.GetCurrentPattern(TextPattern.Pattern);

    public PixelRect GetBounds()
    {
        // The page of a background tab can keep its old place.
        if (Element.Current.IsOffscreen || NativeMethods.GetBounds(window) is not { } outer)
        {
            return default;
        }

        return ToPixelRect(Element.Current.BoundingRectangle).Intersect(outer);
    }

    public IReadOnlyList<IPageField>? GetFields()
    {
        if (_isChromium)
        {
            var found = FindVisibleTexts();
            _texts = found.Texts;
            _textFields = new HashSet<AutomationElement>(found.Fields, ReferenceEqualityComparer.Instance);
            return [.. found.Fields.Select(field => new Field(this, field))];
        }

        var fields = Times.Measure("fields", FindAllFields);
        _hasNoFields = fields.Count == 0;
        return fields;
    }

    private List<IPageField> FindAllFields()
    {
        // One request for all fields together with what has to be known about them. The raw view leaves nothing out.
        var request = new CacheRequest { TreeFilter = UiAutomation.RawViewCondition };
        request.Add(AutomationElement.IsPasswordProperty);
        request.Add(AutomationElement.BoundingRectangleProperty);
        AutomationElementCollection found;
        using (request.Activate())
        {
            found = Element.FindAll(
                TreeScope.Descendants,
                new OrCondition(
                    new PropertyCondition(AutomationElement.IsPasswordProperty, true),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit)));
        }

        return [.. found.Cast<AutomationElement>().Select(field => new Field(this, field))];
    }

    /// <summary>For Chromium, the lines of the texts found by the <see cref="GetFields"/> just before.</summary>
    public IReadOnlyList<IPageLine> GetVisibleLines()
    {
        if (_isChromium)
        {
            return GetChromiumLines();
        }

        var ranges = Times.Measure("visible ranges", Pattern.GetVisibleRanges);
        if (_isClassicEdit && ranges.Length == 1 && GetClassicLines(ranges[0]) is { } classic)
        {
            _marks = ranges;
            return classic;
        }

        // Browsers return one range per line, others one for everything.
        var lines = new List<Line>();
        foreach (var range in ranges)
        {
            Budget?.Check();
            var rectangles = GetRectangles(range);
            if (rectangles.Count > 0 && IsOneLine(rectangles))
            {
                lines.Add(new Line(range, rectangles, times: Times) { CanReadAgain = _hasNoFields });
            }
            else if (rectangles.Count > 0)
            {
                AddLines(range, lines);
            }

            if (lines.Count >= PageReader.MaximumLines)
            {
                break;
            }
        }

        SetMarks(lines);
        return lines;
    }

    public ReportedLook? GetLook(IPageLine first, IPageLine last)
    {
        var range = ((Line)first).Range;
        if (!ReferenceEquals(first, last) && !_isClassicEdit)
        {
            range = range.Clone();
            range.MoveEndpointByRange(TextPatternRangeEndpoint.End, ((Line)last).Range, TextPatternRangeEndpoint.End);
        }

        AutomationTextAttribute[] attributes =
        [
            TextPattern.FontSizeAttribute,
            TextPattern.FontNameAttribute,
            TextPattern.FontWeightAttribute,
            TextPattern.ForegroundColorAttribute,
            TextPattern.IsItalicAttribute,
            TextPattern.UnderlineStyleAttribute,
        ];
        var values = new object?[attributes.Length];
        for (var i = 0; i < attributes.Length; i++)
        {
            var attribute = attributes[i];
            values[i] = Times.Measure("looks", () => range.GetAttributeValue(attribute));
            if (values[i] == TextPattern.MixedAttributeValue)
            {
                return null;
            }
        }

        return new ReportedLook(
            values[1] as string is { Length: > 0 } name ? name : null,
            values[0] as double?,
            values[2] as int?,
            values[4] as bool?,
            values[5] is TextDecorationLineStyle style ? style != TextDecorationLineStyle.None : null,
            values[3] is int color ? Rgb.FromColorRef(color) : null);
    }

    public IReadOnlyList<IPageLine> SplitByLook(IPageLine line) =>
        _isClassicEdit ? [] : Split(((Line)line).Range, TextUnit.Format);

    public IReadOnlyList<PixelRect> GetMarks() => [.. _marks.SelectMany(GetRectangles)];

    private static PixelRect ToPixelRect(Rect rect) =>
        rect.IsEmpty ? default : new PixelRect(rect.Left, rect.Top, rect.Width, rect.Height);

    private static string Describe(AutomationElement.AutomationElementInformation facts) =>
        $"{facts.ControlType.ProgrammaticName}, class \"{facts.ClassName}\", framework \"{facts.FrameworkId}\", at {facts.BoundingRectangle}";

    private List<PixelRect> GetRectangles(TextPatternRange range) => Times.Measure("places", () =>
        range.GetBoundingRectangles().Select(ToPixelRect).Where(rect => !rect.IsEmpty).ToList());

    private void SetMarks(List<Line> lines) => _marks = lines.Count == 0
        ? []
        : [.. new[] { 0, lines.Count / 2, lines.Count - 1 }.Distinct().Select(i => lines[i].Range)];

    /// <summary>Asks for the elements in view, level by level, together with all facts needed about them.</summary>
    private VisibleTextResult<AutomationElement> FindVisibleTexts()
    {
        // The raw view leaves nothing out, such as the text inside links.
        var request = new CacheRequest { TreeFilter = UiAutomation.RawViewCondition };
        request.Add(AutomationElement.IsPasswordProperty);
        request.Add(AutomationElement.IsOffscreenProperty);
        request.Add(AutomationElement.ControlTypeProperty);
        request.Add(AutomationElement.BoundingRectangleProperty);
        using (request.Activate())
        {
            return VisibleTextWalk.Collect(
                Element,
                GetBounds(),
                parent => Times.Measure<IReadOnlyList<AutomationElement>>("elements", () =>
                    [.. parent.FindAll(TreeScope.Children, System.Windows.Automation.Condition.TrueCondition).Cast<AutomationElement>()]),
                child => new PageNode(
                    child.Cached.ControlType == ControlType.Text ? PageNodeKind.Text
                        : child.Cached.ControlType == ControlType.Edit ? PageNodeKind.Field
                        : PageNodeKind.Container,
                    child.GetCachedPropertyValue(AutomationElement.IsPasswordProperty, ignoreDefaultValue: true) as bool?,
                    child.Cached.IsOffscreen,
                    ToPixelRect(child.Cached.BoundingRectangle)),
                () => Budget?.Check());
        }
    }

    private List<Line> GetChromiumLines()
    {
        var pattern = Pattern;
        var lines = new List<Line>();
        foreach (var text in _texts)
        {
            Budget?.Check();
            TextPatternRange range;
            try
            {
                range = Times.Measure("ranges", () => pattern.RangeFromChild(text));
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException)
            {
                // Not part of the page's text, or gone meanwhile.
                continue;
            }

            // Always split: only lines in view have a rectangle, so a single one can also mean a long paragraph of which
            // a single line is in view.
            var field = _textFields.Contains(text) ? text : null;
            lines.AddRange(Split(range, TextUnit.Line, field).Where(line => line.GetRectangles().Count > 0));

            if (lines.Count >= PageReader.MaximumLines)
            {
                break;
            }
        }

        SetMarks(lines);
        return lines;
    }

    /// <summary>Splits a range at the ends of the units inside it. Nothing outside the range is included.</summary>
    private List<Line> Split(TextPatternRange whole, TextUnit unit, AutomationElement? field = null)
    {
        var pieces = new List<Line>();
        var rest = whole;
        while (pieces.Count < PageReader.MaximumLines)
        {
            Budget?.Check();
            var piece = rest.Clone();
            var isLast = Times.Measure("splitting", () =>
            {
                piece.MoveEndpointByRange(TextPatternRangeEndpoint.End, piece, TextPatternRangeEndpoint.Start);
                return piece.MoveEndpointByUnit(TextPatternRangeEndpoint.End, unit, 1) == 0
                    || piece.CompareEndpoints(TextPatternRangeEndpoint.End, whole, TextPatternRangeEndpoint.End) >= 0;
            });
            if (isLast)
            {
                piece = rest;
            }

            pieces.Add(new Line(piece, GetRectangles(piece), times: Times) { CanReadAgain = _isChromium, Field = field });
            if (isLast)
            {
                break;
            }

            rest = rest.Clone();
            rest.MoveEndpointByRange(TextPatternRangeEndpoint.Start, piece, TextPatternRangeEndpoint.End);
        }

        return pieces;
    }

    private static bool IsOneLine(List<PixelRect> rectangles)
    {
        var first = rectangles[0];
        return rectangles.TrueForAll(other =>
            Math.Min(first.Bottom, other.Bottom) - Math.Max(first.Top, other.Top)
                >= Math.Min(first.Height, other.Height) / 2);
    }

    /// <summary>
    /// Finds the lines of a classic edit control without changing a range: reads the visible text once and finds out
    /// where each line starts and ends in it. Null if the answers are not positions in the text; then it is not the
    /// code described above that answers.
    /// </summary>
    private List<Line>? GetClassicLines(TextPatternRange visible)
    {
        var length = visible.CompareEndpoints(TextPatternRangeEndpoint.End, visible, TextPatternRangeEndpoint.Start);
        var text = Times.Measure("texts", () => visible.GetText(-1));
        if (length != text.Length || length < 2)
        {
            return length == text.Length ? [] : null;
        }

        var pattern = Pattern;
        var lines = new List<Line>();
        foreach (var rectangle in GetRectangles(visible))
        {
            Budget?.Check();
            var middle = rectangle.Top + (rectangle.Height / 2);
            var start = Math.Clamp(PositionAt(rectangle.Left + 1, middle), 0, length);
            var end = Math.Clamp(PositionAt(rectangle.Right - 1, middle) + 1, start, length);
            var line = text[start..end];
            var lineBreak = line.AsSpan().IndexOfAny('\r', '\n');
            lines.Add(new Line(visible, [rectangle], lineBreak < 0 ? line : line[..lineBreak]));
        }

        return lines;

        int PositionAt(double x, double y) => pattern.RangeFromPoint(new Point(x, y))
            .CompareEndpoints(TextPatternRangeEndpoint.Start, visible, TextPatternRangeEndpoint.Start);
    }

    private void AddLines(TextPatternRange visible, List<Line> lines)
    {
        var line = visible.Clone();
        line.MoveEndpointByRange(TextPatternRangeEndpoint.End, line, TextPatternRangeEndpoint.Start);
        line.ExpandToEnclosingUnit(TextUnit.Line);
        while (lines.Count < PageReader.MaximumLines
            && line.CompareEndpoints(TextPatternRangeEndpoint.Start, visible, TextPatternRangeEndpoint.End) < 0)
        {
            Budget?.Check();
            var current = line.Clone();
            var rectangles = GetRectangles(current);
            if (rectangles.Count > 0)
            {
                lines.Add(new Line(current, rectangles, times: Times) { CanReadAgain = _hasNoFields });
            }

            if (line.Move(TextUnit.Line, 1) == 0
                || line.CompareEndpoints(TextPatternRangeEndpoint.Start, current, TextPatternRangeEndpoint.Start) <= 0)
            {
                break;
            }
        }
    }

    private sealed class Line(
        TextPatternRange range, IReadOnlyList<PixelRect> rectangles, string? text = null, RequestTimes? times = null) : IPageLine
    {
        /// <summary>For classic edit controls, all visible text; they have only one look anyway.</summary>
        public TextPatternRange Range { get; } = range;

        public IReadOnlyList<PixelRect> GetRectangles() => rectangles;

        public bool CanReadAgain { get; init; }

        /// <summary>The input field the line is in, if any.</summary>
        public AutomationElement? Field { get; init; }

        public PageLineState? ReadAgain()
        {
            // A field can become a password field at any time, for example by "hide password".
            if (!CanReadAgain
                || (Field is not null
                    && Field.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, ignoreDefaultValue: true) is not false))
            {
                return null;
            }

            var places = Range.GetBoundingRectangles().Select(ToPixelRect).ToList();
            return new PageLineState(Range.GetText(-1), LinePlace.Find(places));
        }

        public string GetText() => text ?? times?.Measure("texts", () => Range.GetText(-1)) ?? Range.GetText(-1);
    }

    private sealed class Field(UiaPage page, AutomationElement element) : IPageField
    {
        private TextPatternRange? _range;
        private bool _asked;

        public bool? IsPassword { get; } =
            element.GetCachedPropertyValue(AutomationElement.IsPasswordProperty, ignoreDefaultValue: true) as bool?;

        public PixelRect Bounds { get; } = ToPixelRect(element.Cached.BoundingRectangle);

        public bool? Touches(IPageLine line)
        {
            if (!_asked)
            {
                _asked = true;
                try
                {
                    _range = page.Pattern.RangeFromChild(element);
                }
                catch (Exception e) when (e is InvalidOperationException or ArgumentException)
                {
                    // The field's text is not part of the page's text, or the program does not say.
                }
            }

            if (_range is null)
            {
                // If its place is known, that is enough to keep away from it.
                return Bounds.IsEmpty ? null : false;
            }

            var range = ((Line)line).Range;
            return range.CompareEndpoints(TextPatternRangeEndpoint.Start, _range, TextPatternRangeEndpoint.End) < 0
                && range.CompareEndpoints(TextPatternRangeEndpoint.End, _range, TextPatternRangeEndpoint.Start) > 0;
        }
    }
}
