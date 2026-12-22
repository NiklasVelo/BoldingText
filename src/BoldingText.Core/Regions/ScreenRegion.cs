using BoldingText.Core.Geometry;

namespace BoldingText.Core.Regions;

/// <summary>The part of the screen the user has chosen for the emphasis. It stays there when windows move.</summary>
public static class ScreenRegion
{
    /// <summary>Anything smaller has no room for a word; it was a click, not a choice.</summary>
    public const double MinimumSide = 16;

    /// <summary>The area between the two ends of a drag in any direction; null if it is too small.</summary>
    public static PixelRect? FromDrag(double startX, double startY, double endX, double endY)
    {
        var area = new PixelRect(
            Math.Min(startX, endX), Math.Min(startY, endY), Math.Abs(endX - startX), Math.Abs(endY - startY));
        return area.Width >= MinimumSide && area.Height >= MinimumSide ? area : null;
    }
}

public enum RegionAction
{
    /// <summary>Let the user draw an area.</summary>
    Select,

    /// <summary>The user is drawing and has changed their mind.</summary>
    Cancel,

    /// <summary>Emphasise the whole window again.</summary>
    Lift,
}

/// <summary>What the shortcut for the area does.</summary>
public static class RegionDecision
{
    public static RegionAction Decide(bool isSelecting, bool hasRegion) =>
        isSelecting ? RegionAction.Cancel : hasRegion ? RegionAction.Lift : RegionAction.Select;
}
