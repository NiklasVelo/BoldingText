using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;

namespace BoldingText.Core.Capture;

/// <summary>
/// The text element of another program's window. All rectangles are physical screen pixels. It is made for few, large
/// requests: every request goes to another process.
/// </summary>
public interface IPageSource
{
    /// <summary>The part of the element that lies inside its window.</summary>
    PixelRect GetBounds();

    /// <summary>The lines in view.</summary>
    IReadOnlyList<IPageLine> GetVisibleLines();

    /// <summary>The look shared by all text from the first to the last line, or null if it differs.</summary>
    ReportedLook? GetLook(IPageLine first, IPageLine last);

    /// <summary>Splits a line where its look changes.</summary>
    IReadOnlyList<IPageLine> SplitByLook(IPageLine line);
}

/// <summary>A line of text, or a part of one.</summary>
public interface IPageLine
{
    /// <summary>One or more rectangles; several if the line consists of pieces.</summary>
    IReadOnlyList<PixelRect> GetRectangles();

    string GetText();
}

/// <summary>What a program says about its text. Everything can be unknown and nothing is certain.</summary>
public sealed record ReportedLook(
    string? FontName,
    double? FontPoints,
    int? Weight,
    bool? IsItalic,
    bool? IsUnderlined,
    Rgb? Foreground);
