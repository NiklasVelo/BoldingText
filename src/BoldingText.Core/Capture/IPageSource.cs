using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;

namespace BoldingText.Core.Capture;

/// <summary>
/// The text element of another program's window. All rectangles are physical screen pixels. Unlike
/// <see cref="ITextTarget"/>, it is made for few, large requests: every request goes to another process.
/// </summary>
public interface IPageSource
{
    /// <summary>Whether the element itself holds a password; null if that cannot be found out.</summary>
    bool? IsPassword { get; }

    /// <summary>The part of the element that lies inside its window.</summary>
    PixelRect GetBounds();

    /// <summary>
    /// The input fields whose text could be among the visible lines, or null if they cannot be found out. Called before
    /// <see cref="GetVisibleLines"/>.
    /// </summary>
    IReadOnlyList<IPageField>? GetFields();

    /// <summary>
    /// The lines in view. Must not read their text, unless the element is a plain text field without other fields inside.
    /// </summary>
    IReadOnlyList<IPageLine> GetVisibleLines();

    /// <summary>The look shared by all text from the first to the last line, or null if it differs.</summary>
    ReportedLook? GetLook(IPageLine first, IPageLine last);

    /// <summary>Splits a line where its look changes.</summary>
    IReadOnlyList<IPageLine> SplitByLook(IPageLine line);

    /// <summary>
    /// Some rectangles of the text found by the last <see cref="GetVisibleLines"/>, cheap to get and different as soon
    /// as the text scrolls. Reads no text.
    /// </summary>
    IReadOnlyList<PixelRect> GetMarks();
}

/// <summary>An input field inside a page.</summary>
public interface IPageField
{
    /// <summary>Null if the field gives no clear answer.</summary>
    bool? IsPassword { get; }

    /// <summary>Empty if the field is not in view.</summary>
    PixelRect Bounds { get; }

    /// <summary>Whether the text of the line contains text of the field; null if that cannot be found out.</summary>
    bool? Touches(IPageLine line);
}

/// <summary>A line of text, or a part of one.</summary>
public interface IPageLine
{
    /// <summary>One or more rectangles; several if the line consists of pieces.</summary>
    IReadOnlyList<PixelRect> GetRectangles();

    string GetText();

    /// <summary>
    /// Asks again for text and place of this line only. Null if that is not possible, or if the text may not be read
    /// any more.
    /// </summary>
    PageLineState? ReadAgain();
}

/// <summary>What a program says about its text. Everything can be unknown and nothing is certain.</summary>
public sealed record ReportedLook(
    string? FontName,
    double? FontPoints,
    int? Weight,
    bool? IsItalic,
    bool? IsUnderlined,
    Rgb? Foreground);
