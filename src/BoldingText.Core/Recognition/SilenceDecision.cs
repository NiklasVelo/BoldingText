namespace BoldingText.Core.Recognition;

/// <summary>What may be done with a window, going by what it says about its content.</summary>
public enum SilenceAccess
{
    /// <summary>It describes something that may be read. Only that is read, selected area or not.</summary>
    AsDescribed,

    /// <summary>It is silent, and the user has not selected an area in it.</summary>
    OnlyInArea,

    /// <summary>It is silent in the selected area. The user has to be told what that means before anything is read.</summary>
    HintFirst,

    /// <summary>It is silent in the selected area, and the user knows. The area is read except for known fields.</summary>
    Open,

    /// <summary>It did not answer, which is something else than having nothing to say. Nothing is read.</summary>
    NotAnswering,

    /// <summary>It should have more to say, or asking failed. A password could have been missed, so nothing is read.</summary>
    Unclear,
}

/// <summary>
/// Tells windows that say nothing about their content, such as games and remote desktops, from windows that would, but
/// could not be asked properly. Only the first may be read in an area the user has selected.
/// </summary>
public static class SilenceDecision
{
    /// <param name="map">What the window has said about the part to be read; null if asking failed.</param>
    /// <param name="isAskable">Whether Windows lets the app ask this program at all.</param>
    /// <param name="isAnswering">Whether the program reacts to messages now.</param>
    /// <param name="hasSharedText">Whether the window has shared text before.</param>
    /// <param name="windowClass">The class of the window.</param>
    /// <param name="hasArea">Whether the user has selected an area in this window.</param>
    /// <param name="isHinted">Whether the user has been told that passwords cannot be recognised in this window.</param>
    public static SilenceAccess Decide(
        SurfaceMap? map,
        bool isAskable,
        bool isAnswering,
        bool hasSharedText,
        string windowClass,
        bool hasArea,
        bool isHinted)
    {
        if (map is { MayReadAnything: true })
        {
            return SilenceAccess.AsDescribed;
        }

        // Windows answers in place of a program that it may not or cannot ask. That looks like silence, too.
        if (map is not { SaysNothing: true } || !isAskable)
        {
            return SilenceAccess.Unclear;
        }

        if (!isAnswering)
        {
            return SilenceAccess.NotAnswering;
        }

        // Browsers describe their pages. If one does not, it is not ready.
        return hasSharedText || RecognitionDecision.PreparesLate(windowClass) ? SilenceAccess.Unclear
            : !hasArea ? SilenceAccess.OnlyInArea
            : isHinted ? SilenceAccess.Open
            : SilenceAccess.HintFirst;
    }
}
