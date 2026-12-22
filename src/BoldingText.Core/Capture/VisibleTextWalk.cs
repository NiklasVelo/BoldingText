using BoldingText.Core.Geometry;

namespace BoldingText.Core.Capture;

public enum PageNodeKind
{
    /// <summary>Text, if there is nothing inside it.</summary>
    Text,

    /// <summary>An input field; its content counts as one text.</summary>
    Field,

    /// <summary>Anything else, such as a paragraph or a table.</summary>
    Container,
}

/// <param name="Kind">What the program says the element is.</param>
/// <param name="IsPassword">Null if there is no clear answer.</param>
/// <param name="IsOffscreen">Whether the program says that it cannot be seen.</param>
/// <param name="Bounds">Its place on screen; empty if unknown.</param>
public readonly record struct PageNode(PageNodeKind Kind, bool? IsPassword, bool IsOffscreen, PixelRect Bounds);

/// <param name="Texts">The visible elements with text, in the order of the page.</param>
/// <param name="Fields">All input fields in view, and everything that could be a password.</param>
public sealed record VisibleTextResult<T>(IReadOnlyList<T> Texts, IReadOnlyList<T> Fields);

/// <summary>
/// Finds the visible texts of a page without going through all of it: whatever lies outside the view is not opened. The
/// effort depends on what can be seen, not on the length of the page.
/// </summary>
public static class VisibleTextWalk
{
    /// <param name="root">The page. Its own answers must have been checked before.</param>
    /// <param name="view">The visible area.</param>
    /// <param name="getChildren">Asks the program for everything directly inside an element; one request.</param>
    /// <param name="describe">Facts that came with the element; no request.</param>
    /// <param name="check">Called before each request, to end the walk when the time is over.</param>
    public static VisibleTextResult<T> Collect<T>(
        T root,
        PixelRect view,
        Func<T, IReadOnlyList<T>> getChildren,
        Func<T, PageNode> describe,
        Action check)
    {
        ArgumentNullException.ThrowIfNull(getChildren);
        ArgumentNullException.ThrowIfNull(describe);
        ArgumentNullException.ThrowIfNull(check);
        var texts = new List<T>();
        var fields = new List<T>();
        var open = new Stack<(T Element, PageNodeKind Kind)>();
        open.Push((root, PageNodeKind.Container));
        while (open.TryPop(out var next))
        {
            if (next.Kind == PageNodeKind.Field)
            {
                texts.Add(next.Element);
                continue;
            }

            check();
            var children = getChildren(next.Element);
            if (children.Count == 0 && next.Kind == PageNodeKind.Text)
            {
                texts.Add(next.Element);
            }

            // Backwards, because the last one pushed is opened first.
            for (var i = children.Count - 1; i >= 0; i--)
            {
                var node = describe(children[i]);

                // Without a place, only the program's own answer counts.
                if (node.IsOffscreen || (!node.Bounds.IsEmpty && node.Bounds.Intersect(view).IsEmpty))
                {
                    continue;
                }

                if (node.IsPassword != false || node.Kind == PageNodeKind.Field)
                {
                    fields.Add(children[i]);
                }

                // Only a clear "no" lets anyone look inside.
                if (node.IsPassword == false)
                {
                    open.Push((children[i], node.Kind));
                }
            }
        }

        return new VisibleTextResult<T>(texts, fields);
    }
}
