using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;

namespace BoldingText.Core.Tracking;

/// <param name="Words">The words to show, at their present places.</param>
/// <param name="Moved">How many of them have moved.</param>
/// <param name="Back">How many were gone and stand there again.</param>
/// <param name="Gone">Where words were that are not there any more.</param>
/// <param name="IsWaiting">Whether some stand on an empty place, so that the next look should follow soon.</param>
public sealed record MemoryResult(
    IReadOnlyList<ShownWord> Words, int Moved, int Back, IReadOnlyList<PixelRect> Gone, bool IsWaiting)
{
    public bool HasChanged => Moved > 0 || Back > 0 || Gone.Count > 0 || IsWaiting;
}

/// <summary>
/// Follows words from picture to picture and remembers for a while those that are gone. A single picture can be misleading:
/// a program is just painting its window anew, or a page is caught on its way. If the words can be found again in one of the
/// next pictures, they get their emphasis back at once, without a new reading. This also helps when scrolling back.
/// </summary>
/// <remarks>For one window. Holds small pictures of the words in memory only, see <see cref="WordPrint"/>.</remarks>
public sealed class WordMemory
{
    private const int MaximumWords = 1500;

    private static readonly TimeSpan KeepTime = TimeSpan.FromSeconds(20);

    /// <summary>For this long, words are looked for everywhere and not only in their place.</summary>
    private static readonly TimeSpan SearchTime = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Many programs clear a part of their window before they paint it anew. For this long, words stay on an empty place.
    /// </summary>
    private static readonly TimeSpan EmptyTime = TimeSpan.FromMilliseconds(100);

    private readonly Dictionary<WordDrawing, TimeSpan> _emptySince = new(ReferenceEqualityComparer.Instance);
    private readonly List<LostWord> _lost = [];

    /// <summary>Follows the words into a new picture, see <see cref="WordFollower.Follow"/>.</summary>
    /// <param name="words">The words shown, at their last places.</param>
    /// <param name="now">What the window looks like now, without any emphasis.</param>
    /// <param name="covered">What other windows cover.</param>
    /// <param name="before">The last picture; null if something was covered then and is not any more.</param>
    /// <param name="time">When the picture was taken.</param>
    public MemoryResult Follow(
        IReadOnlyList<ShownWord> words,
        ScreenImage now,
        IReadOnlyList<PixelRect> covered,
        ScreenImage? before,
        TimeSpan time)
    {
        ArgumentNullException.ThrowIfNull(words);
        ArgumentNullException.ThrowIfNull(now);
        ArgumentNullException.ThrowIfNull(covered);

        // Words on an empty place were not found in the last picture, so being the same as there says nothing.
        var follow = WordFollower.Follow(words, now, covered, _emptySince.Count == 0 ? before : null);
        var result = follow.Words;
        IReadOnlyList<PixelRect> gone = [];
        _lost.RemoveAll(entry => time - entry.Since > KeepTime);
        List<LostWord> earlier = [.. _lost];
        if (follow.HasChanged)
        {
            var found = new HashSet<WordDrawing>(result.Select(word => word.Drawing), ReferenceEqualityComparer.Instance);
            var missing = words.Where(word => !found.Contains(word.Drawing)).ToList();
            var (x, y) = (0, 0);
            if (follow.Moved > 0)
            {
                _emptySince.Clear();
                (x, y) = FindMainMove(words, result);
                foreach (var entry in earlier)
                {
                    (entry.X, entry.Y) = (entry.X + x, entry.Y + y);
                }

                gone = [.. missing.Select(word => word.Area)];
            }
            else
            {
                var waiting = KeepOnEmptyPlaces(missing, now, time);
                result = waiting.Count == 0 ? result : [.. result, .. waiting];
                missing.RemoveAll(waiting.Contains);
                gone = [.. missing.Select(word => word.Area)];
            }

            _lost.AddRange(missing.Select(word => new LostWord(word, time) { X = x, Y = y }));
        }
        else
        {
            _emptySince.Clear();
        }

        var isNew = before is null || !now.IsSameIn(before, PixelArea.Around(now.Bounds, now));
        var moves = follow.Moved > 0 ? FindMoves(words, result) : [];
        var back = isNew && _lost.Count > 0 ? FindAgain(earlier, moves, result, now, covered, time) : [];
        if (back.Count > 0)
        {
            result = [.. result, .. back];
            var drawings = new HashSet<WordDrawing>(back.Select(word => word.Drawing), ReferenceEqualityComparer.Instance);
            _lost.RemoveAll(entry => drawings.Contains(entry.Word.Drawing));
        }

        if (_lost.Count > MaximumWords)
        {
            _lost.RemoveRange(0, _lost.Count - MaximumWords);
        }

        return new MemoryResult(result, follow.Moved, back.Count, gone, _emptySince.Count > 0);
    }

    /// <summary>Remembers words that were read but could not be found in the present picture.</summary>
    public void Add(IEnumerable<ShownWord> words, TimeSpan time) => _lost.AddRange(words.Select(word => new LostWord(word, time)));

    /// <summary>Forgets everything, as after a change of the settings: the old emphasis must not come back.</summary>
    public void Clear()
    {
        _lost.Clear();
        _emptySince.Clear();
    }

    private static ShownWord Move(ShownWord word, int x, int y) => word with { X = word.X + x, Y = word.Y + y };

    private static (int X, int Y) FindMainMove(IReadOnlyList<ShownWord> before, IReadOnlyList<ShownWord> after) =>
        FindMoves(before, after)[0];

    /// <summary>How far words have moved, first what most of them did.</summary>
    private static List<(int X, int Y)> FindMoves(IEnumerable<ShownWord> before, IEnumerable<ShownWord> after)
    {
        var places = new Dictionary<WordDrawing, ShownWord>(ReferenceEqualityComparer.Instance);
        foreach (var word in before)
        {
            places[word.Drawing] = word;
        }

        return
        [
            .. after
                .Select(word => (X: word.X - places[word.Drawing].X, Y: word.Y - places[word.Drawing].Y))
                .Where(move => move != (0, 0))
                .GroupBy(move => move)
                .OrderByDescending(group => group.Count())
                .Select(group => group.Key),
        ];
    }

    private HashSet<ShownWord> KeepOnEmptyPlaces(List<ShownWord> missing, ScreenImage now, TimeSpan time)
    {
        var since = new Dictionary<WordDrawing, TimeSpan>(_emptySince, ReferenceEqualityComparer.Instance);
        _emptySince.Clear();
        var kept = new HashSet<ShownWord>(ReferenceEqualityComparer.Instance);
        foreach (var word in missing)
        {
            var start = since.GetValueOrDefault(word.Drawing, time);
            if (time - start < EmptyTime && word.Print.IsEmptyIn(now, word.X, word.Y))
            {
                _emptySince[word.Drawing] = start;
                kept.Add(word);
            }
        }

        return kept;
    }

    /// <param name="earlier">Words that were lost before this picture.</param>
    /// <param name="moves">How the words that are shown have moved in this picture.</param>
    /// <param name="shown">Words that have been found already.</param>
    /// <param name="now">The new picture.</param>
    /// <param name="covered">What other windows cover.</param>
    /// <param name="time">When it was taken.</param>
    private List<ShownWord> FindAgain(
        List<LostWord> earlier,
        List<(int X, int Y)> moves,
        IReadOnlyList<ShownWord> shown,
        ScreenImage now,
        IReadOnlyList<PixelRect> covered,
        TimeSpan time)
    {
        // What was only recognised must not come back beside what the program itself says.
        var isExact = shown.Any(word => word.IsExact);
        var recent = new List<ShownWord>();
        var standing = new List<ShownWord>();
        foreach (var entry in earlier.Where(entry => entry.Word.IsExact || !isExact))
        {
            if (time - entry.Since <= SearchTime)
            {
                // From where it was, whatever others have done since: a few words can seem to have moved to another line with
                // the same text, and that must not lead the search for all the rest astray.
                recent.Add(entry.Word);
            }
            else if (Move(entry.Word, entry.X, entry.Y) is var word && Stands(word))
            {
                standing.Add(word);
            }
        }

        if (recent.Count > 0)
        {
            var found = WordFollower.Follow(recent, now, []).Words;
            standing.InsertRange(0, found);
            moves = [.. moves, .. FindMoves(recent, found)];
        }

        // A single word does not show a way of its own, but it may have gone with the others. This is also for those that were
        // lost just now.
        var drawings = new HashSet<WordDrawing>(standing.Select(word => word.Drawing), ReferenceEqualityComparer.Instance);
        standing.AddRange(
            from entry in _lost
            where time - entry.Since <= SearchTime && (entry.Word.IsExact || !isExact) && !drawings.Contains(entry.Word.Drawing)
            let word = moves.Select(move => Move(entry.Word, move.X, move.Y)).FirstOrDefault(Stands)
            where word is not null
            select word);

        if (standing.Count == 0)
        {
            return standing;
        }

        var places = new WordFollower.WordPlaces(shown);
        var back = new List<ShownWord>();
        foreach (var word in standing)
        {
            if (places.FindAt(word.Area).Count == 0 && !covered.Any(area => !area.Intersect(word.Area).IsEmpty))
            {
                places.Add(word);
                back.Add(word);
            }
        }

        return back;

        bool Stands(ShownWord word) => word.Print.CouldMatch(now, word.X, word.Y) && word.Print.Matches(now, word.X, word.Y);
    }

    /// <summary>A word that is gone, at the place where it was last seen.</summary>
    private sealed class LostWord(ShownWord word, TimeSpan since)
    {
        public ShownWord Word => word;

        public TimeSpan Since => since;

        /// <summary>How far the text around it has moved to the right since then.</summary>
        public int X { get; set; }

        /// <summary>How far the text around it has moved down since then.</summary>
        public int Y { get; set; }
    }
}
