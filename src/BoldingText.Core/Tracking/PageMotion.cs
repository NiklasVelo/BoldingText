namespace BoldingText.Core.Tracking;

/// <summary>How much has moved on a page between two pictures.</summary>
/// <param name="Visible">Emphasised words before that no other window covers.</param>
/// <param name="Moved">How many of them stand elsewhere now.</param>
/// <param name="Gone">How many cannot be found any more.</param>
/// <param name="ChangedShare">Which share of the picture is different, from 0 to 1.</param>
public readonly record struct PageMotion(int Visible, int Moved, int Gone, double ChangedShare = 0)
{
    /// <summary>
    /// Enough to say that a page that is being scrolled has not come to rest, even if only a part of the window scrolls. A
    /// number that counts or a film is not enough.
    /// </summary>
    public bool IsNoticeable => Visible == 0
        ? ChangedShare > 0.2
        : Moved + Gone >= Math.Min(Visible, Math.Max(3, Visible * 0.1));

    /// <summary>Whether there is another page now, or another part of it.</summary>
    public bool IsMostlyNew => Visible > 0 && (Moved + Gone) * 2 > Visible;

    /// <summary>Whether the page as a whole has moved, which tells scrolling without knowing what it was done with.</summary>
    public bool IsScrolling => Moved >= 2 && IsMostlyNew;
}
