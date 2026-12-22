namespace BoldingText.Core.Tracking;

/// <summary>Spreads out checks, so that a slow program is not kept busy by them.</summary>
public static class CheckPacing
{
    /// <summary>Checks take at most a tenth of the time.</summary>
    private const int RestFactor = 9;

    /// <summary>How long to wait after a check that took <paramref name="duration"/>.</summary>
    public static TimeSpan RestAfter(TimeSpan duration, TimeSpan minimum)
    {
        var rest = duration * RestFactor;
        return rest > minimum ? rest : minimum;
    }
}
