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

    /// <summary>Somebody waits for the new lines of the window in front, even if its program is slow.</summary>
    private static readonly TimeSpan LongestFrontRest = TimeSpan.FromMilliseconds(250);

    /// <summary>So often in a row, a reading that has failed is repeated at once.</summary>
    private const int MaximumRepeats = 3;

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
    /// <param name="movingFor">For how long emphasised words have been moving without a pause; zero if they rest.</param>
    public static bool IsReadingDue(
        UnreadContent unread, TimeSpan sinceReading, TimeSpan duration, bool isFront, TimeSpan movingFor = default)
    {
        // Something never rests, such as a film or the background of a game. New text can still stand on it.
        var seldom = Max(TimeSpan.FromSeconds(isFront ? 1.5 : 6), 4 * duration);
        if (movingFor > TimeSpan.Zero)
        {
            // What is read while a page is scrolled does not fit it any more afterwards, and holds up the next reading.
            return (unread.IsMoving || !unread.Resting.IsEmpty) && movingFor >= seldom && sinceReading >= seldom;
        }

        if (!unread.Resting.IsEmpty)
        {
            return sinceReading >= (isFront
                ? Max(TimeSpan.FromMilliseconds(60), Min(duration, LongestFrontRest))
                : Max(TimeSpan.FromMilliseconds(500), duration));
        }

        return unread.IsMoving && sinceReading >= seldom;
    }

    /// <summary>
    /// Whether a reading came at a bad moment, so that it does not count and is repeated at once: the program has told its
    /// text, but much of it does not stand there, as directly after scrolling.
    /// </summary>
    /// <param name="total">How many words the program has told.</param>
    /// <param name="notFound">How many of them were not in their place.</param>
    /// <param name="repeats">How often this has been so in a row. Some pages can never be read better.</param>
    public static bool ShouldRepeat(int total, int notFound, int repeats) =>
        repeats < MaximumRepeats && total > 5 && notFound * 4 > total;

    private static TimeSpan Min(TimeSpan first, TimeSpan second) => first < second ? first : second;

    private static TimeSpan Max(TimeSpan first, TimeSpan second) => first > second ? first : second;
}
