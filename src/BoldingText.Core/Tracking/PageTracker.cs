using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;

namespace BoldingText.Core.Tracking;

/// <summary>What came of reading a window: new words, and which part of it needs no further reading.</summary>
/// <param name="Words">The words with their places in the picture.</param>
/// <param name="Picture">The whole window at that time.</param>
/// <param name="Area">The part that was read.</param>
/// <param name="Readable">The part of the window that can have text.</param>
public record ReadWords(IReadOnlyList<ShownWord> Words, ScreenImage Picture, PixelRect Area, PixelRect Readable)
{
    /// <summary>Where the picture has changed while the program was asked.</summary>
    public IReadOnlyList<PixelRect> Unsteady { get; init; } = [];

    /// <summary>Whether it came at a bad moment, so that it is good for what was found, but not for the rest.</summary>
    public bool IsRepeated { get; init; }

    public override string ToString() => $"{nameof(ReadWords)} ({Words.Count} words)";
}

/// <param name="Words">The words to show, at their present places.</param>
/// <param name="Unread">What is new and should be read.</param>
/// <param name="Moved">How many words have moved.</param>
/// <param name="Gone">How many words are not there any more.</param>
/// <param name="Back">How many were gone and stand there again.</param>
/// <param name="HasChanged">Whether the next look should follow soon.</param>
/// <param name="Motion">How much of the page has moved.</param>
public sealed record TrackResult(
    IReadOnlyList<ShownWord> Words, UnreadContent Unread, int Moved, int Gone, int Back, bool HasChanged, PageMotion Motion)
{
    public override string ToString() => $"{nameof(TrackResult)} ({Words.Count} words)";
}

/// <summary>
/// Follows the words of one window from picture to picture and takes in what was read meanwhile. A reading may be much older
/// than the last picture: its words count only where they stand now.
/// </summary>
/// <remarks>Only one look at a time, but on any thread. Holds the last picture in memory only.</remarks>
public sealed class PageTracker
{
    /// <summary>Menus fade out: they can still be seen when Windows says that they are gone.</summary>
    private static readonly TimeSpan FadeTime = TimeSpan.FromMilliseconds(250);

    private readonly ChangeMap _map = new();
    private readonly WordMemory _memory = new();
    private readonly List<(PixelRect Area, TimeSpan LastSeen)> _recentlyCovered = [];
    private IReadOnlyList<ShownWord> _words = [];
    private IReadOnlyList<PixelRect> _lastCovered = [];
    private ScreenImage? _picture;
    private PixelRect _readable;

    /// <param name="now">What the window looks like now, without any emphasis.</param>
    /// <param name="covering">What other windows cover, relative to the window.</param>
    /// <param name="time">When the picture was taken.</param>
    /// <param name="reading">What was read since the last look; null if nothing.</param>
    /// <param name="replaceAll">Whether what is shown is out of date as a whole, as after a change of the settings.</param>
    public TrackResult Look(
        ScreenImage now, IReadOnlyList<PixelRect> covering, TimeSpan time, ReadWords? reading = null, bool replaceAll = false)
    {
        ArgumentNullException.ThrowIfNull(now);
        ArgumentNullException.ThrowIfNull(covering);
        var covered = AddRecent(covering, time);
        var before = _picture;
        var changed = before is null || !now.IsSameIn(before, PixelArea.Around(now.Bounds, now)) ? _map.Look(now, time) : 0;
        var follow = _memory.Follow(
            _words, now, covered, Stacking.AreStillCovered(_lastCovered, covered) ? before : null, time);
        (_lastCovered, _picture) = (covered, now);
        Forget(follow.Gone);
        var result = follow.Words;
        if (reading is not null)
        {
            // The window may have moved on since the picture in which the words were found.
            var read = WordFollower.Follow(reading.Words, now, covered, reading.Picture);
            result = WordFollower.Merge(result, read.Words, replaceAll);
            if (replaceAll)
            {
                // Words that are covered now have not been read with these settings.
                _map.Forget(now.Bounds);
                _memory.Clear();
            }

            if (!reading.IsRepeated)
            {
                _map.MarkRead(reading.Picture, reading.Area);
            }

            Forget(read.Gone);
            _memory.Add(
                reading.Words.ExceptBy(
                    read.Words.Select(word => word.Drawing), word => word.Drawing, ReferenceEqualityComparer.Instance),
                time);
            Forget(reading.Unsteady);
            _readable = reading.Readable;
        }

        _words = result;
        return new TrackResult(
            result,
            _map.FindUnread(time, _readable.IsEmpty ? now.Bounds : _readable, covered),
            follow.Moved,
            follow.Gone.Count,
            follow.Back,
            follow.HasChanged,
            follow.Motion with { ChangedShare = changed });
    }

    private void Forget(IReadOnlyList<PixelRect> areas)
    {
        foreach (var area in areas)
        {
            _map.Forget(area);
        }
    }

    private List<PixelRect> AddRecent(IReadOnlyList<PixelRect> covered, TimeSpan now)
    {
        _recentlyCovered.RemoveAll(entry => covered.Contains(entry.Area) || now - entry.LastSeen > FadeTime);
        _recentlyCovered.AddRange(covered.Distinct().Select(area => (area, now)));
        return [.. _recentlyCovered.Select(entry => entry.Area)];
    }
}
