using BoldingText.Core.Geometry;

namespace BoldingText.Core.Targets;

public enum ElementKind
{
    Document,
    Edit,
    Other,
}

/// <param name="Kind">What the program says the element is.</param>
/// <param name="HasText">Whether its text can be read with positions.</param>
/// <param name="IsOffscreen">Whether the program says that it is hidden, such as a page in a background tab.</param>
/// <param name="Bounds">Its place on screen.</param>
/// <param name="HasFocus">Whether the keyboard focus is on it or inside it.</param>
public sealed record ElementFacts(
    ElementKind Kind, bool HasText, bool IsOffscreen, PixelRect Bounds, bool HasFocus);

/// <summary>Chooses the element of a window to emphasise.</summary>
public static class TargetChooser
{
    /// <summary>If less of the window shares its text, recognising all of it helps more.</summary>
    private const double MinimumShare = 0.25;

    /// <summary>
    /// Pages before input fields, so that a browser's address bar or a search box never wins over the page; among
    /// equals, the one with the focus, then the first.
    /// </summary>
    /// <param name="elements">What was found.</param>
    /// <param name="window">The place of the window.</param>
    /// <returns>The index of the element, or -1.</returns>
    public static int Choose(IReadOnlyList<ElementFacts> elements, PixelRect window)
    {
        ArgumentNullException.ThrowIfNull(elements);
        var best = -1;
        var highest = 0;
        for (var i = 0; i < elements.Count; i++)
        {
            var rank = elements[i].Bounds is var area && area.Width * area.Height >= window.Width * window.Height * MinimumShare
                ? Rank(elements[i])
                : 0;
            if (rank > highest)
            {
                (best, highest) = (i, rank);
            }
        }

        return best;
    }

    private static int Rank(ElementFacts element)
    {
        if (!element.HasText || element.IsOffscreen || element.Bounds.IsEmpty)
        {
            return 0;
        }

        return element.Kind switch
        {
            ElementKind.Document => 3,
            ElementKind.Edit => 1,
            _ => 0,
        } + (element.HasFocus && element.Kind != ElementKind.Other ? 1 : 0);
    }
}
