using BoldingText.Core.Geometry;

namespace BoldingText.Core.Capture;

/// <summary>A text element on screen. All rectangles are physical screen pixels.</summary>
public interface ITextTarget
{
    /// <summary>
    /// Whether the element holds a password; null if that cannot be found out.
    /// Callers must ask this before any other member and stop unless the answer is false.
    /// </summary>
    bool? IsPassword { get; }

    PixelRect GetBounds();

    /// <summary>The visible text and where it starts, or null if there is none.</summary>
    VisibleText? GetVisibleText();

    IEnumerable<ITextLine> GetVisibleLines();
}

/// <summary>One line of text as it is laid out on screen.</summary>
public interface ITextLine
{
    string Text { get; }

    /// <summary>
    /// Rectangles of a part of the line, given as UTF-16 positions in <see cref="Text"/>.
    /// Empty if the part cannot be located reliably.
    /// </summary>
    IReadOnlyList<PixelRect> Locate(int start, int length);
}

/// <param name="Text">The visible text.</param>
/// <param name="Anchor">Rectangle of its first line; it moves when the content scrolls.</param>
public sealed record VisibleText(string Text, PixelRect Anchor)
{
    /// <summary>Leaves out the text so that it cannot end up in a log or an error message.</summary>
    public override string ToString() => $"{nameof(VisibleText)} ({Text.Length} characters)";
}
