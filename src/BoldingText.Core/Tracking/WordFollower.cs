using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;

namespace BoldingText.Core.Tracking;

/// <param name="Words">The words that still stand somewhere, at their present places.</param>
/// <param name="Moved">How many of them have moved.</param>
/// <param name="Gone">Where words were that are not there any more.</param>
public sealed record FollowResult(IReadOnlyList<ShownWord> Words, int Moved, IReadOnlyList<PixelRect> Gone)
{
    public bool HasChanged => Moved > 0 || Gone.Count > 0;
}

/// <summary>
/// Keeps the emphasis on its words, by pictures alone. Each word stands for itself: if it is unchanged, its emphasis stays,
/// whatever happens around it. If words have moved together, as in scrolling, their emphasis moves along. Only the emphasis
/// of words that cannot be found any more goes.
/// </summary>
public static class WordFollower
{
    /// <summary>Text in several parts of a window can move in different ways at once.</summary>
    private const int MaximumMoves = 4;

    /// <summary>Words by which a movement is looked for.</summary>
    private const int Guides = 10;

    /// <param name="words">The words at their last places.</param>
    /// <param name="now">What the window looks like now, without any emphasis.</param>
    /// <param name="covered">What other windows cover. Nothing is known about words there.</param>
    /// <param name="before">
    /// The picture in which all of the words were found at these places; saves time. Null if some of them were covered then
    /// and are not any more.
    /// </param>
    public static FollowResult Follow(
        IReadOnlyList<ShownWord> words, ScreenImage now, IReadOnlyList<PixelRect> covered, ScreenImage? before = null)
    {
        ArgumentNullException.ThrowIfNull(words);
        ArgumentNullException.ThrowIfNull(now);
        ArgumentNullException.ThrowIfNull(covered);
        var stays = new bool[words.Count];
        var unknown = new List<int>();
        var lost = new List<int>();
        for (var i = 0; i < words.Count; i++)
        {
            var word = words[i];
            var isHidden = covered.Any(area => !area.Intersect(word.Area).IsEmpty);
            if (isHidden)
            {
                unknown.Add(i);
            }

            stays[i] = isHidden
                || (before is not null && now.IsSameIn(before, word.Zone))
                || word.Print.Matches(now, word.X, word.Y);
            if (!stays[i])
            {
                lost.Add(i);
            }
        }

        if (lost.Count == 0)
        {
            return new FollowResult(words, 0, []);
        }

        var moved = new Dictionary<int, (ShownWord Word, int X, int Y)>();
        for (var round = 0; round < MaximumMoves && lost.Count > 1; round++)
        {
            if (FindMove([.. lost.Select(i => words[i])], now) is not { } move)
            {
                break;
            }

            foreach (var i in lost)
            {
                var word = words[i] with { X = words[i].X + move.X, Y = words[i].Y + move.Y };
                if (word.Print.Matches(now, word.X, word.Y) && !covered.Any(area => !area.Intersect(word.Area).IsEmpty))
                {
                    moved[i] = (word, move.X, move.Y);
                }
            }

            lost.RemoveAll(moved.ContainsKey);
        }

        if (moved.Count > 0)
        {
            // What moved beside a window has probably moved below it, too.
            foreach (var i in unknown)
            {
                stays[i] = false;
            }
        }

        // A word can only go where no other one stands.
        var standing = new Dictionary<ShownWord, int>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < words.Count; i++)
        {
            if (stays[i])
            {
                standing[words[i]] = i;
            }
        }

        var places = new WordPlaces(standing.Keys);
        var arrived = new Dictionary<int, ShownWord>();
        foreach (var (i, (word, x, y)) in moved)
        {
            MakeWay(i, word, x, y);
        }

        var result = new List<ShownWord>(words.Count);
        var gone = new List<PixelRect>();
        for (var i = 0; i < words.Count; i++)
        {
            if (arrived.TryGetValue(i, out var word))
            {
                result.Add(word);
            }
            else if (stays[i])
            {
                result.Add(words[i]);
            }
            else
            {
                gone.Add(words[i].Area);
            }
        }

        return new FollowResult(result, arrived.Count, gone);

        // If the same text stands in several lines, a word can seem to have stayed although the page was scrolled: another
        // line with this text has come to its place. Then it has gone on as well, and leaves its place to the other.
        bool MakeWay(int i, ShownWord word, int x, int y)
        {
            var others = places.FindAt(word.Area);
            foreach (var other in others)
            {
                if (!standing.TryGetValue(other, out var j))
                {
                    return false;
                }

                var next = other with { X = other.X + x, Y = other.Y + y };
                if (!next.Print.Matches(now, next.X, next.Y) || covered.Any(area => !area.Intersect(next.Area).IsEmpty))
                {
                    return false;
                }

                standing.Remove(other);
                places.Remove(other);
                if (!MakeWay(j, next, x, y))
                {
                    standing[other] = j;
                    places.Add(other);
                    return false;
                }
            }

            places.Add(word);
            arrived[i] = word;
            return true;
        }
    }

    /// <summary>
    /// Puts newly read words among those that are shown. Whatever is shown and still right stays exactly as it is, so
    /// reading the same again changes nothing on the screen.
    /// </summary>
    /// <param name="shown">The words shown, at their present places.</param>
    /// <param name="read">The new ones, at their present places.</param>
    /// <param name="replaceAll">Whether what is shown is out of date as a whole, as after a change of the settings.</param>
    public static IReadOnlyList<ShownWord> Merge(IReadOnlyList<ShownWord> shown, IReadOnlyList<ShownWord> read, bool replaceAll)
    {
        ArgumentNullException.ThrowIfNull(shown);
        ArgumentNullException.ThrowIfNull(read);
        if (replaceAll)
        {
            return read;
        }

        // What the program itself says is better than what was recognised before.
        var isExact = read.Any(word => word.IsExact);
        var kept = shown.Where(word => word.IsExact || !isExact).ToList();
        var places = new WordPlaces(kept);
        var replaced = new HashSet<ShownWord>(ReferenceEqualityComparer.Instance);
        var added = new List<ShownWord>();
        foreach (var word in read)
        {
            var here = places.FindAt(word.Area);
            if (here.Count == 0)
            {
                added.Add(word);
            }
            else if (word.IsExact && !(here.Count == 1 && LooksLike(word, here[0])))
            {
                replaced.UnionWith(here);
                added.Add(word);
            }
        }

        return added.Count == 0 && kept.Count == shown.Count ? shown : [.. kept.Where(word => !replaced.Contains(word)), .. added];
    }

    private static bool LooksLike(ShownWord first, ShownWord second) =>
        first.Drawing.Chunk is { } a && second.Drawing.Chunk is { } b
        && a.Text == b.Text
        && Math.Abs(a.Left + first.X - b.Left - second.X) < 1
        && Math.Abs(a.Baseline + first.Y - b.Baseline - second.Y) < 1
        && Math.Abs(a.HorizontalScale - b.HorizontalScale) < 0.05
        && (a.Foreground, a.Background) == (b.Foreground, b.Background);

    /// <summary>How far most of the words have moved, up, down or sideways; null if they are gone.</summary>
    private static (int X, int Y)? FindMove(IReadOnlyList<ShownWord> words, ScreenImage now)
    {
        // Long words are seldom mistaken for others. Taken from all over the window, because some have left it.
        var step = Math.Max(1, words.Count / Guides);
        var guides = words.Chunk(step).Select(group => group.MaxBy(word => word.Print.Strokes)!).ToList();
        var votes = new Dictionary<(int X, int Y), int>();
        for (var distance = 1; distance < Math.Max(now.Width, now.Height); distance++)
        {
            foreach (var move in new (int X, int Y)[] { (0, distance), (0, -distance), (distance, 0), (-distance, 0) })
            {
                var count = guides.Count(guide => guide.Print.CouldMatch(now, guide.X + move.X, guide.Y + move.Y)
                    && guide.Print.Matches(now, guide.X + move.X, guide.Y + move.Y));
                if (count > guides.Count / 2 && IsMove(move))
                {
                    // Repeated text fits in several places, and then looks right in each. The nearest is most likely.
                    return move;
                }

                if (count > 0)
                {
                    votes[move] = count;
                }
            }
        }

        // Most of the words have left the window.
        foreach (var (move, _) in votes.OrderByDescending(vote => vote.Value)
            .ThenBy(vote => Math.Abs(vote.Key.X) + Math.Abs(vote.Key.Y)).Take(MaximumMoves))
        {
            if (IsMove(move))
            {
                return move;
            }
        }

        return null;

        bool IsMove((int X, int Y) move) =>
            words.Where(word => word.Print.Matches(now, word.X + move.X, word.Y + move.Y)).Take(2).Count() == 2;
    }

    /// <summary>Finds words by their place without comparing each with all others.</summary>
    internal sealed class WordPlaces
    {
        private const int RowHeight = 32;
        private readonly Dictionary<int, List<ShownWord>> _rows = [];

        public WordPlaces(IEnumerable<ShownWord> words)
        {
            foreach (var word in words)
            {
                Add(word);
            }
        }

        public void Add(ShownWord word)
        {
            foreach (var row in GetRows(word.Area))
            {
                if (!_rows.TryGetValue(row, out var words))
                {
                    _rows[row] = words = [];
                }

                words.Add(word);
            }
        }

        public void Remove(ShownWord word)
        {
            foreach (var row in GetRows(word.Area))
            {
                _rows[row].RemoveAll(other => ReferenceEquals(other, word));
            }
        }

        /// <summary>Words that share more than their smoothed edges with an area.</summary>
        public List<ShownWord> FindAt(PixelRect area)
        {
            var found = new List<ShownWord>();
            foreach (var word in GetRows(area).SelectMany(row => _rows.GetValueOrDefault(row) ?? []))
            {
                if (word.Area.Intersect(area) is { Width: > 3, Height: > 3 } && !found.Exists(other => ReferenceEquals(other, word)))
                {
                    found.Add(word);
                }
            }

            return found;
        }

        private static IEnumerable<int> GetRows(PixelRect area)
        {
            var first = (int)Math.Floor(area.Top / RowHeight);
            return Enumerable.Range(first, (int)Math.Floor(area.Bottom / RowHeight) - first + 1);
        }
    }
}
