namespace BoldingText.Core.Tracking;

/// <summary>
/// How often a window is looked at and read. Looking is a comparison of pictures and cheap; reading asks the program or
/// recognises text. Both rest longer the longer they take, so that a slow program or computer is not kept busy.
/// </summary>
public static class Pacing
{
    /// <summary>For this long after emphasised words have moved or gone, the next change is likely at once.</summary>
    private static readonly TimeSpan BusyTime = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan CalmAfter = TimeSpan.FromSeconds(1.5);

    /// <summary>How long to wait after a look at the window.</summary>
    /// <param name="duration">
    /// How long the look kept the computer busy. Waiting for a picture does not count for the window in front, or its emphasis
    /// would follow at half the speed.
    /// </param>
    /// <param name="isFront">Whether it is the window in front.</param>
    /// <param name="sinceChange">Time since emphasised words last moved or changed.</param>
    /// <param name="sinceInput">Time since the last input anywhere on the computer.</param>
    public static TimeSpan RestAfterLook(TimeSpan duration, bool isFront, TimeSpan sinceChange, TimeSpan sinceInput)
    {
        var milliseconds = sinceChange < BusyTime ? (isFront ? 15 : 60)
            : !isFront ? 400
            : sinceInput < CalmAfter ? 45
            : 200;
        return Max(TimeSpan.FromMilliseconds(milliseconds), duration);
    }

    /// <summary>Whether unread content is reason enough to read again now.</summary>
    /// <param name="unread">What has changed since it was read.</param>
    /// <param name="sinceReading">Time since the last reading ended.</param>
    /// <param name="duration">How long that took.</param>
    /// <param name="isFront">Whether it is the window in front.</param>
    public static bool IsReadingDue(UnreadContent unread, TimeSpan sinceReading, TimeSpan duration, bool isFront)
    {
        if (!unread.Resting.IsEmpty)
        {
            return sinceReading >= Max(TimeSpan.FromMilliseconds(isFront ? 60 : 500), duration);
        }

        // Something never rests, such as a film or the background of a game. New text can still stand on it.
        return unread.IsMoving && sinceReading >= Max(TimeSpan.FromSeconds(isFront ? 1.5 : 6), 4 * duration);
    }

    private static TimeSpan Max(TimeSpan first, TimeSpan second) => first > second ? first : second;
}
