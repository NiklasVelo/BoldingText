using BoldingText.Core.Geometry;

namespace BoldingText.Core.Recognition;

public enum SurfaceKind
{
    /// <summary>Shows something and takes no input, such as a label, a picture or a button.</summary>
    Display,

    /// <summary>Takes input, or could. Only a clear "no password" makes it readable.</summary>
    Input,

    /// <summary>
    /// Anything else, such as a pane or a group. What is inside tells what it shows. If nothing is inside, it can show
    /// anything, so it needs a clear "no password" too.
    /// </summary>
    Container,
}

/// <param name="Kind">What the program says the element is.</param>
/// <param name="IsPassword">Null if there is no clear answer.</param>
/// <param name="IsOffscreen">Whether the program says that it cannot be seen.</param>
/// <param name="Bounds">Its place on screen; empty if unknown.</param>
public readonly record struct SurfaceNode(SurfaceKind Kind, bool? IsPassword, bool IsOffscreen, PixelRect Bounds);

/// <summary>Which parts of a window a picture may be taken from for text recognition.</summary>
/// <remarks>
/// A picture does not say what is a password. So text recognition gets to see only what the program has described and
/// what cannot be a password. The rest is erased before, not sorted out afterwards.
/// </remarks>
/// <param name="Readable">What may be read, as far as <paramref name="Protected"/> does not cover it.</param>
/// <param name="Protected">Password fields and everything that could be one.</param>
/// <param name="HasPassword">Whether there is a password field for certain.</param>
/// <param name="IsCertain">
/// False if there is a password field without a place, or more elements than can be checked. Then nothing may be read.
/// </param>
public sealed record SurfaceMap(
    IReadOnlyList<PixelRect> Readable, IReadOnlyList<PixelRect> Protected, bool HasPassword, bool IsCertain)
{
    /// <summary>Checking more would take too long, and the window would change meanwhile.</summary>
    public const int MaximumElements = 4000;

    /// <summary>Fields are drawn with a border and smoothed edges.</summary>
    private const double SafetyMargin = 2;

    public bool MayReadAnything => IsCertain && Readable.Count > 0;

    /// <summary>Goes through the elements of a window that lie in view.</summary>
    /// <param name="root">The window.</param>
    /// <param name="rootNode">Facts about the window itself.</param>
    /// <param name="view">The part of the screen to be read.</param>
    /// <param name="getChildren">Asks for everything directly inside an element; one request.</param>
    /// <param name="describe">Facts that came with the element; no request.</param>
    /// <param name="passwords">
    /// All password fields of the window wherever they are, also those outside of the element they belong to.
    /// </param>
    /// <param name="check">Called before each request, to end the walk when the time is over.</param>
    public static SurfaceMap Collect<T>(
        T root,
        SurfaceNode rootNode,
        PixelRect view,
        Func<T, IReadOnlyList<T>> getChildren,
        Func<T, SurfaceNode> describe,
        IEnumerable<SurfaceNode> passwords,
        Action check)
    {
        ArgumentNullException.ThrowIfNull(getChildren);
        ArgumentNullException.ThrowIfNull(describe);
        ArgumentNullException.ThrowIfNull(passwords);
        ArgumentNullException.ThrowIfNull(check);
        var readable = new List<PixelRect>();
        var secret = new List<PixelRect>();
        var (hasPassword, isCertain, count) = (false, true, 0);
        foreach (var password in passwords)
        {
            Protect(password with { IsPassword = true });
        }

        var open = new Stack<(T Element, SurfaceNode Node)>();

        // That the window as a whole is no password field says nothing about what it draws. So its own answer does not
        // count, only what it tells about its content.
        open.Push((root, rootNode with { Kind = SurfaceKind.Container, IsPassword = null }));
        while (isCertain && open.TryPop(out var next))
        {
            var (element, node) = next;
            if (node.IsPassword == true || (node.Kind == SurfaceKind.Input && node.IsPassword != false))
            {
                // Nothing inside is asked for: it is out of bounds as a whole.
                Protect(node);
                continue;
            }

            check();
            var children = getChildren(element);
            count += children.Count;
            isCertain &= count <= MaximumElements;
            if (node.Kind != SurfaceKind.Container || (children.Count == 0 && node.IsPassword == false))
            {
                Add(readable, node.Bounds);
            }
            else if (children.Count == 0)
            {
                Protect(node);
            }

            for (var i = children.Count - 1; i >= 0; i--)
            {
                var child = describe(children[i]);

                // A place in view counts more than the claim to be hidden.
                var isInView = child.Bounds.IsEmpty ? !child.IsOffscreen : !child.Bounds.Intersect(view).IsEmpty;
                if (isInView)
                {
                    open.Push((children[i], child));
                }
            }
        }

        return new SurfaceMap(readable, secret, hasPassword, isCertain);

        void Protect(SurfaceNode node)
        {
            hasPassword |= node.IsPassword == true;
            if (!node.Bounds.IsEmpty)
            {
                Add(secret, node.Bounds.Grow(SafetyMargin));
            }
            else if (!node.IsOffscreen && (node.IsPassword == true || node.Kind == SurfaceKind.Input))
            {
                isCertain = false;
            }
        }

        void Add(List<PixelRect> areas, PixelRect bounds)
        {
            var area = bounds.Intersect(view);
            if (!area.IsEmpty)
            {
                areas.Add(area);
            }
        }
    }

    /// <summary>Whether nothing has moved, appeared or changed its kind since the other map was made.</summary>
    public bool Matches(SurfaceMap other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return IsCertain == other.IsCertain && Same(Readable, other.Readable) && Same(Protected, other.Protected);

        static bool Same(IReadOnlyList<PixelRect> first, IReadOnlyList<PixelRect> second) =>
            first.Count == second.Count && first.Zip(second).All(pair => pair.First.IsCloseTo(pair.Second));
    }

    /// <summary>Whether a word may be used: completely inside readable elements and away from everything protected.</summary>
    public bool Allows(PixelRect word)
    {
        if (!IsCertain || word.IsEmpty || Protected.Any(area => !area.Intersect(word).IsEmpty))
        {
            return false;
        }

        // The recognised place can be a little larger than the letters.
        var core = word.Grow(-Math.Min(2, Math.Min(word.Width, word.Height) / 4));
        return Readable.Any(area => area.Contains(core));
    }
}
