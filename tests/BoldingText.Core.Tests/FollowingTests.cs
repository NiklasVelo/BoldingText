using BoldingText.Core.Formatting;
using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;
using BoldingText.Core.Layout;
using BoldingText.Core.Recognition;
using BoldingText.Core.Tracking;
using Canvas = BoldingText.Core.Tests.PageLayoutTests.Canvas;

namespace BoldingText.Core.Tests;

/// <summary>Draws lines of text, finds the words once, and then only follows them through further pictures.</summary>
public class WordFollowerTests
{
    private const int LineHeight = 30;
    private static readonly PixelRect Page = new(0, 0, 500, 300);
    private static readonly Rgb White = new(255, 255, 255);
    private static readonly Rgb Black = new(0, 0, 0);

    private static readonly string[] Lines =
    [
        "The quick brown fox", "jumps over lazy dogs", "while seven gulls", "wait beside the wall", "nobody hurries today",
        "ropes creak softly", "a radio plays below", "crates change hands", "pencils help thinking", "larger plans exist",
    ];

    private static readonly Rgb Dark = new(40, 60, 90);

    private static Canvas NewPage() => new(Page, White) { HasDistinctLetters = true };

    /// <summary>A page that is scrolled down by some pixels.</summary>
    internal static Canvas Draw(int scrolled = 0, params (int Line, string Text)[] edits)
    {
        var canvas = NewPage();
        for (var i = 0; i < Lines.Length; i++)
        {
            var top = 10 + (i * LineHeight) - scrolled;
            if (top >= 0 && top + LineHeight <= Page.Height)
            {
                var text = edits.Where(edit => edit.Line == i).Select(edit => edit.Text).FirstOrDefault() ?? Lines[i];
                canvas.Draw(text, 20, top, Black, 0);
            }
        }

        return canvas;
    }

    private static IReadOnlyList<ShownWord> Read(ScreenImage image, bool exact, Func<int, (double Top, string Text)?> getLine)
    {
        if (!exact)
        {
            var words = new List<RecognizedWord>();
            for (var i = 0; getLine(i) is { } line; i++)
            {
                var x = 20;
                foreach (var word in line.Text.Split(' '))
                {
                    words.Add(new RecognizedWord(word, new PixelRect(x, line.Top + 1.5, word.Length * 10, 17)));
                    x += (word.Length + 1) * 10;
                }
            }

            return RecognizedLayout.Arrange(words, image, [], EmphasisOptions.Default, 700).Words;
        }

        var runs = new List<Capture.TextRun>();
        for (var i = 0; getLine(i) is { } line; i++)
        {
            runs.Add(new Capture.TextRun(
                line.Text, new PixelRect(20, line.Top, line.Text.Length * 10, 22), new("Block", 15, 400, false, false, Black)));
        }

        return ShownWord.From(
            PageLayout.Arrange(
                new Capture.PageContent(Page, runs, []), image, [], default, 1, EmphasisOptions.Default, new PageLayoutTests.BlockFont()).Chunks,
            image);
    }

    internal static IReadOnlyList<ShownWord> ReadPage(bool exact, int lines = 9) =>
        Read(Draw().ToImage(), exact, i => i < lines ? (10 + (i * LineHeight), Lines[i]) : null);

    private static int CountWords(IEnumerable<string> lines) => lines.Sum(line => line.Split(' ').Length);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Finds_all_words_to_follow(bool exact) => Assert.Equal(
        CountWords(Lines.Take(9)), ReadPage(exact).Count);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Without_a_change_everything_stays_the_same_object(bool exact)
    {
        var words = ReadPage(exact);
        var result = WordFollower.Follow(words, Draw().ToImage(), []);
        Assert.Same(words, result.Words);
        Assert.False(result.HasChanged);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_the_edited_word_loses_its_emphasis(bool exact)
    {
        var words = ReadPage(exact);
        var result = WordFollower.Follow(words, Draw(0, (3, "wait beside the hall")).ToImage(), []);

        // All words are different except for the "wall" in the fourth line.
        var gone = Assert.Single(result.Gone);
        Assert.Equal((180, 100), (gone.Left - (gone.Left % 5), gone.Top - (gone.Top % 5)));
        Assert.Equal(words.Count - 1, result.Words.Count);
        Assert.All(result.Words, word => Assert.Contains(words, other => ReferenceEquals(other, word)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(45)]
    [InlineData(150)]
    [InlineData(-13)]
    public void Scrolling_moves_the_emphasis_along(int distance)
    {
        // Begins in the middle for scrolling back.
        var start = distance < 0 ? 90 : 0;
        var before = Draw(start).ToImage();
        var words = Read(before, true, i => i < 6 ? (10 + ((i + (start / LineHeight)) * LineHeight) - start, Lines[i + (start / LineHeight)]) : null);
        var result = WordFollower.Follow(words, Draw(start + distance).ToImage(), [], before);

        Assert.Equal(result.Words.Count, result.Moved);
        Assert.All(result.Words, word => Assert.Equal((0, -distance), (word.X, word.Y)));

        // Only what has left the page is gone, and the drawings are the same.
        Assert.All(result.Gone, area => Assert.True(area.Top - distance < 10 || area.Bottom - distance > Page.Height - 10));
        Assert.True(result.Words.Count >= 3);
        Assert.All(result.Words, word => Assert.Contains(words, other => ReferenceEquals(other.Drawing, word.Drawing)));
    }

    [Fact]
    public void Scrolling_step_by_step_loses_nothing_that_stays_in_view()
    {
        var before = Draw().ToImage();
        var words = ReadPage(exact: true);
        for (var scrolled = 0; scrolled <= 120; scrolled += 8)
        {
            var now = Draw(scrolled).ToImage();
            words = WordFollower.Follow(words, now, [], before).Words;
            before = now;
        }

        Assert.Equal(CountWords(Lines.Skip(4).Take(5)), words.Count);
        Assert.All(words, word => Assert.Equal(-120, word.Y));
    }

    [Fact]
    public void A_new_line_pushes_down_only_what_is_below_it()
    {
        var canvas = NewPage();
        for (var i = 0; i < 8; i++)
        {
            canvas.Draw(Lines[i], 20, 10 + ((i + (i >= 3 ? 1 : 0)) * LineHeight), Black, 0);
        }

        canvas.Draw("something new here", 20, 100, Black, 0);
        var result = WordFollower.Follow(ReadPage(exact: true, lines: 8), canvas.ToImage(), []);

        Assert.Empty(result.Gone);
        Assert.All(result.Words, word => Assert.Equal(word.Drawing.Area.Top < 95 ? 0 : LineHeight, word.Y));
    }

    [Fact]
    public void Repeated_lines_move_by_the_smallest_distance_that_fits()
    {
        Canvas Repeat(int scrolled)
        {
            var canvas = NewPage();
            for (var i = 0; i < 8; i++)
            {
                canvas.Draw(Lines[i % 2], 20, 50 + (i * LineHeight) - scrolled, Black, 0);
            }

            return canvas;
        }

        var words = Read(Repeat(0).ToImage(), true, i => i < 8 ? (50 + (i * LineHeight), Lines[i % 2]) : null);
        var result = WordFollower.Follow(words, Repeat(10).ToImage(), []);
        Assert.Empty(result.Gone);
        Assert.All(result.Words, word => Assert.Equal(-10, word.Y));
    }

    [Fact]
    public void Lines_with_the_same_text_all_keep_their_emphasis_when_scrolled()
    {
        // As in a list or a log. After scrolling by two lines, the third and the fifth show the same text as before, and the
        // first needs the words that seem to have stayed in the third.
        int[] order = [3, 4, 0, 1, 0, 2, 0, 5];
        Canvas Repeat(int scrolled)
        {
            var canvas = NewPage();
            for (var i = 0; i < order.Length; i++)
            {
                if (10 + ((i - scrolled) * LineHeight) is > 0 and var top)
                {
                    canvas.Draw(Lines[order[i]], 20, top, Black, 0);
                }
            }

            return canvas;
        }

        var words = Read(Repeat(0).ToImage(), true, i => i < order.Length ? (10 + (i * LineHeight), Lines[order[i]]) : null);
        var now = Repeat(2).ToImage();
        var result = WordFollower.Follow(words, now, []);

        Assert.All(result.Words, word => Assert.True(word.Print.Matches(now, word.X, word.Y)));
        Assert.Equal(CountWords(order.Skip(2).Select(i => Lines[i])), result.Words.Count);
        Assert.Equal(6, result.Words.Select(word => word.Area.Top).Distinct().Count());
        Assert.Equal(CountWords(order.Take(2).Select(i => Lines[i])), result.Gone.Count);
    }

    [Fact]
    public void Text_that_rests_keeps_its_emphasis_while_everything_behind_it_moves()
    {
        ScreenImage Frame(int seed)
        {
            var canvas = new Canvas(new PixelRect(50, 30, 600, 200), White);
            RecognizedLayoutTests.Noise(canvas, seed);
            canvas.Draw("standing text", 70, 50, White, 0);
            return canvas.ToImage();
        }

        var words = RecognizedLayout.Arrange(
            [new("standing", new PixelRect(70, 51.5, 80, 17)), new("text", new PixelRect(160, 51.5, 40, 17))],
            Frame(0), [], EmphasisOptions.Default, 700).Words;
        Assert.Equal(2, words.Count);
        for (var seed = 1; seed < 50; seed++)
        {
            Assert.Same(words, WordFollower.Follow(words, Frame(seed), []).Words);
        }

        var empty = new Canvas(new PixelRect(50, 30, 600, 200), White);
        RecognizedLayoutTests.Noise(empty, 1);
        Assert.Empty(WordFollower.Follow(words, empty.ToImage(), []).Words);
    }

    [Fact]
    public void Movement_beside_the_text_does_not_matter()
    {
        var words = ReadPage(exact: true);
        for (var x = 260; x < 480; x += 20)
        {
            var canvas = Draw();
            canvas.Fill(new PixelRect(x, 0, 15, 300), Black);
            Assert.Same(words, WordFollower.Follow(words, canvas.ToImage(), []).Words);
        }
    }

    [Fact]
    public void Another_background_matters_only_where_it_is_painted_over()
    {
        var canvas = new Canvas(Page, new Rgb(255, 200, 200)) { HasDistinctLetters = true };
        canvas.Draw(Lines[0], 20, 10, Black, 0);
        Assert.Empty(WordFollower.Follow(ReadPage(exact: true, lines: 1), canvas.ToImage(), []).Words);
        Assert.Equal(4, WordFollower.Follow(ReadPage(exact: false, lines: 1), canvas.ToImage(), []).Words.Count);
    }

    [Theory]
    [InlineData("The quick brown foxy", 1)] // A letter more.
    [InlineData("The quick brown fo", 1)]
    [InlineData("The quicker brown fox", 3)] // The rest of the line moves; "The" stays.
    public void Notices_typing(string text, int changed)
    {
        foreach (var exact in new[] { true, false })
        {
            var result = WordFollower.Follow(ReadPage(exact), Draw(0, (0, text)).ToImage(), []);
            Assert.Equal(changed, result.Moved + result.Gone.Count);
        }
    }

    [Fact]
    public void The_blinking_text_cursor_is_no_change()
    {
        var words = ReadPage(exact: true);
        var canvas = Draw();
        canvas.Fill(new PixelRect(210, 10, 1, 22), Black); // Right behind "fox".
        Assert.Same(words, WordFollower.Follow(words, canvas.ToImage(), []).Words);
    }

    [Theory]
    [InlineData(18)] // Before the first letter, as at the beginning of a line.
    [InlineData(60)] // Between "The" and "quick".
    [InlineData(210)] // Behind "fox".
    public void A_word_read_beside_the_text_cursor_stays_when_the_cursor_blinks(int x)
    {
        var canvas = Draw();
        canvas.Fill(new PixelRect(x, 10, 1, 22), Black);
        var withCursor = canvas.ToImage();
        var runs = new[] { new Capture.TextRun(Lines[0], new PixelRect(20, 10, 190, 22), new("Block", 15, 400, false, false, Black)) };
        var words = ShownWord.From(
            PageLayout.Arrange(
                new Capture.PageContent(Page, runs, []), withCursor, [], new PixelRect(x, 10, 1, 22), 1, EmphasisOptions.Default, new PageLayoutTests.BlockFont()).Chunks,
            withCursor);
        Assert.Equal(4, words.Count);

        Assert.Same(words, WordFollower.Follow(words, Draw().ToImage(), []).Words);
        Assert.Same(words, WordFollower.Follow(words, withCursor, []).Words);
    }

    [Fact]
    public void A_word_recognised_beside_the_text_cursor_stays_when_the_cursor_blinks()
    {
        var canvas = Draw();
        canvas.Fill(new PixelRect(210, 8, 1, 24), Black);
        var words = Read(canvas.ToImage(), false, i => i == 0 ? (10, Lines[0]) : null);
        Assert.Equal(4, words.Count);
        Assert.Same(words, WordFollower.Follow(words, Draw().ToImage(), []).Words);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_text_cursor_may_stand_on_a_letter(bool turnsColors)
    {
        var words = ReadPage(exact: true);
        var original = Draw().ToImage();
        var canvas = Draw();
        for (var y = 10; y < 32; y++)
        {
            canvas.Fill(new PixelRect(81, y, 1, 1), turnsColors && original[81, y] == Black ? White : Black);
        }

        Assert.Same(words, WordFollower.Follow(words, canvas.ToImage(), []).Words);
    }

    [Fact]
    public void Keeps_what_another_window_covers_until_it_can_be_seen_again()
    {
        var words = ReadPage(exact: true);
        var window = new PixelRect(0, 0, 500, 100);
        var canvas = Draw();
        canvas.Fill(window, Dark);
        Assert.Same(words, WordFollower.Follow(words, canvas.ToImage(), [window]).Words);

        // The page has been scrolled below the window. Nobody knows where the covered words are now.
        var scrolled = Draw(30);
        scrolled.Fill(window, Dark);
        var result = WordFollower.Follow(words, scrolled.ToImage(), [window]);
        Assert.All(result.Words, word => Assert.Equal(-30, word.Y));
        Assert.All(result.Words, word => Assert.True(word.Area.Top >= 100));
        Assert.NotEmpty(result.Words);
    }

    [Fact]
    public void Another_page_leaves_nothing()
    {
        var canvas = NewPage();
        for (var i = 0; i < 9; i++)
        {
            canvas.Draw("ZZZZZZZ XXXXXXXXXXXX YYYY", 25, 14 + (i * LineHeight), Dark, 3);
        }

        Assert.Empty(WordFollower.Follow(ReadPage(exact: true), canvas.ToImage(), []).Words);
    }

    [Fact]
    public void Reading_the_same_again_changes_nothing()
    {
        foreach (var exact in new[] { true, false })
        {
            var words = ReadPage(exact);
            Assert.Same(words, WordFollower.Merge(words, ReadPage(exact), replaceAll: false));
        }
    }

    [Fact]
    public void A_word_that_was_missed_this_time_stays()
    {
        var words = ReadPage(exact: false);
        Assert.Same(words, WordFollower.Merge(words, [.. words.Skip(3)], replaceAll: false));
        Assert.Same(words, WordFollower.Merge(words, [], replaceAll: false));
    }

    [Fact]
    public void New_words_are_added_and_the_others_stay_the_same_objects()
    {
        var some = ReadPage(exact: true, lines: 4);
        var merged = WordFollower.Merge(some, ReadPage(exact: true, lines: 6), replaceAll: false);
        Assert.Equal(CountWords(Lines.Take(6)), merged.Count);
        Assert.All(some, word => Assert.Contains(merged, other => ReferenceEquals(other, word)));
    }

    [Fact]
    public void Scrolling_and_reading_lead_to_each_line_exactly_once()
    {
        var moved = WordFollower.Follow(ReadPage(exact: true), Draw(60).ToImage(), []).Words;
        var read = Read(Draw(60).ToImage(), true, i => i < 7 ? (10 + (i * LineHeight), Lines[i + 2]) : null);
        var merged = WordFollower.Merge(moved, read, replaceAll: false);
        Assert.Equal(CountWords(Lines.Skip(2).Take(7)), merged.Count);
        Assert.Equal(moved.Count, merged.Count(word => word.Y == -60));
    }

    [Fact]
    public void What_the_program_says_replaces_what_was_recognised()
    {
        var exact = ReadPage(exact: true);
        Assert.Equal(exact, WordFollower.Merge(ReadPage(exact: false), exact, replaceAll: false));
        Assert.Same(exact, WordFollower.Merge(exact, ReadPage(exact: false), replaceAll: false));
    }

    [Fact]
    public void Another_setting_replaces_everything_in_one_step()
    {
        var read = ReadPage(exact: true, lines: 3);
        Assert.Same(read, WordFollower.Merge(ReadPage(exact: true), read, replaceAll: true));
    }

    [Fact]
    public void Descriptions_hold_no_text()
    {
        var word = ReadPage(exact: true)[0];
        Assert.DoesNotContain("The", $"{word} {word.Drawing}", StringComparison.Ordinal);
    }
}

/// <summary>Uses the pages of <see cref="WordFollowerTests"/>.</summary>
public class WordMemoryTests
{
    private static readonly Rgb White = new(255, 255, 255);
    private static readonly PixelRect Page = new(0, 0, 500, 300);
    private readonly WordMemory _memory = new();
    private ScreenImage? _before;

    private static ScreenImage Empty => new Canvas(Page, White).ToImage();

    private static ScreenImage Other
    {
        get
        {
            var canvas = new Canvas(Page, White) { HasDistinctLetters = true };
            for (var i = 0; i < 9; i++)
            {
                canvas.Draw("ZZZZZZZ XXXXXXXXXXXX YYYY", 25, 14 + (i * 30), new Rgb(40, 60, 90), 3);
            }

            return canvas.ToImage();
        }
    }

    private MemoryResult Look(IReadOnlyList<ShownWord> words, ScreenImage now, int time, params PixelRect[] covered)
    {
        var result = _memory.Follow(words, now, covered, _before, TimeSpan.FromMilliseconds(time));
        _before = now;
        return result;
    }

    [Fact]
    public void Without_a_change_everything_stays_the_same_object()
    {
        var words = WordFollowerTests.ReadPage(exact: true);
        for (var time = 0; time < 500; time += 50)
        {
            var result = Look(words, WordFollowerTests.Draw().ToImage(), time);
            Assert.Same(words, result.Words);
            Assert.False(result.HasChanged);
        }
    }

    [Fact]
    public void Words_stay_while_the_window_is_painted_anew()
    {
        var words = WordFollowerTests.ReadPage(exact: true);
        Look(words, WordFollowerTests.Draw().ToImage(), 0);
        var empty = Look(words, Empty, 50);
        Assert.Equal(words.Count, empty.Words.Count);
        Assert.Empty(empty.Gone);
        Assert.True(empty.IsWaiting);

        var again = Look(empty.Words, WordFollowerTests.Draw().ToImage(), 90);
        Assert.Equal(words.Count, again.Words.Count);
        Assert.False(again.HasChanged);
    }

    [Fact]
    public void Words_go_if_their_place_stays_empty()
    {
        var words = WordFollowerTests.ReadPage(exact: true);
        Look(words, WordFollowerTests.Draw().ToImage(), 0);
        var empty = Look(words, Empty, 50);

        // The picture is the same as the last one, in which the words were missing already.
        var later = Look(empty.Words, Empty, 160);
        Assert.Empty(later.Words);
        Assert.Equal(words.Count, later.Gone.Count);
        Assert.False(later.IsWaiting);
    }

    [Fact]
    public void Other_text_takes_the_emphasis_away_at_once()
    {
        var words = WordFollowerTests.ReadPage(exact: true);
        Look(words, WordFollowerTests.Draw().ToImage(), 0);
        var result = Look(words, Other, 50);
        Assert.Empty(result.Words);
        Assert.False(result.IsWaiting);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(45)] // The page went on moving meanwhile.
    public void One_misleading_picture_costs_no_reading(int scrolled)
    {
        var words = WordFollowerTests.ReadPage(exact: true);
        Look(words, WordFollowerTests.Draw().ToImage(), 0);
        Assert.Empty(Look(words, Other, 50).Words);

        var result = Look([], WordFollowerTests.Draw(scrolled).ToImage(), 100);
        var expected = WordFollower.Follow(words, WordFollowerTests.Draw(scrolled).ToImage(), []).Words;
        Assert.Equal(expected.Count, result.Back);
        Assert.All(result.Words, word => Assert.Equal(-scrolled, word.Y));
        Assert.All(result.Words, word => Assert.Contains(words, other => ReferenceEquals(other.Drawing, word.Drawing)));
        Assert.Same(result.Words, Look(result.Words, WordFollowerTests.Draw(scrolled).ToImage(), 150).Words);
    }

    [Fact]
    public void Scrolling_back_brings_the_words_back()
    {
        var words = WordFollowerTests.ReadPage(exact: true);
        var shown = words;
        for (var i = 0; i <= 24; i++)
        {
            // Down and back again within ten seconds.
            shown = Look(shown, WordFollowerTests.Draw(10 * (12 - Math.Abs(12 - i))).ToImage(), i * 400).Words;
        }

        Assert.Equal(words.Count, shown.Count);
        Assert.All(shown, word => Assert.Equal((0, 0), (word.X, word.Y)));
    }

    [Fact]
    public void Words_do_not_come_back_onto_others_below_windows_or_after_a_long_time()
    {
        var page = WordFollowerTests.Draw().ToImage();
        var words = WordFollowerTests.ReadPage(exact: true);
        Look(words, page, 0);
        Look(words, Other, 50);
        Assert.Equal(0, Look(words, page, 100).Back);

        Look(words, Other, 150);
        Assert.Equal(0, Look([], page, 200, Page).Back);
        Look([], Other, 250);
        Assert.Equal(0, Look([], page, 30000).Back);
    }

    [Fact]
    public void After_another_setting_the_old_emphasis_does_not_come_back()
    {
        var words = WordFollowerTests.ReadPage(exact: true);
        Look(words, WordFollowerTests.Draw().ToImage(), 0);
        Look(words, Other, 50);
        _memory.Clear();
        Assert.Empty(Look([], WordFollowerTests.Draw().ToImage(), 100).Words);
    }

    [Fact]
    public void Read_words_that_were_missed_in_one_picture_are_found_in_the_next()
    {
        var words = WordFollowerTests.ReadPage(exact: true);
        Look([], Other, 0);
        _memory.Add(words, TimeSpan.Zero);
        Assert.Equal(words.Count, Look([], WordFollowerTests.Draw().ToImage(), 50).Back);
    }
}

public class ChangeMapTests
{
    private static readonly PixelRect Page = new(0, 0, 200, 100);
    private static readonly Rgb Black = new(0, 0, 0);
    private readonly ChangeMap _map = new();

    private static TimeSpan Ms(int value) => TimeSpan.FromMilliseconds(value);

    private static ScreenImage Screen(params PixelRect[] dark)
    {
        var canvas = new Canvas(Page, new Rgb(255, 255, 255));
        foreach (var area in dark)
        {
            canvas.Fill(area, Black);
        }

        return canvas.ToImage();
    }

    private UnreadContent Find(int time, params PixelRect[] covered) => _map.FindUnread(Ms(time), Page, covered);

    private void ReadAll()
    {
        _map.Look(Screen(), Ms(0));
        _map.MarkRead(Screen(), Page);
    }

    [Fact]
    public void Everything_is_new_until_it_has_been_read()
    {
        _map.Look(Screen(), Ms(0));
        Assert.Equal(new UnreadContent(default, true), Find(50));
        Assert.Equal(new UnreadContent(Page, false), Find(100));
        _map.MarkRead(Screen(), Page);
        Assert.Equal(default, Find(1000));
    }

    [Fact]
    public void Only_the_changed_part_has_to_be_read_once_it_rests()
    {
        ReadAll();
        var spot = new PixelRect(100, 50, 5, 5);
        _map.Look(Screen(spot), Ms(500));
        Assert.True(Find(550).IsMoving);
        _map.Look(Screen(spot), Ms(600));
        Assert.Equal(new UnreadContent(new PixelRect(96, 48, 16, 16), false), Find(600));
        Assert.Equal(default, Find(600, new PixelRect(90, 40, 40, 40))); // Below another window.
    }

    [Fact]
    public void What_never_rests_is_only_moving()
    {
        ReadAll();
        for (var i = 0; i < 20; i++)
        {
            _map.Look(Screen(new PixelRect(i * 3, 20, 5, 5)), Ms(i * 40));
        }

        Assert.True(Find(770).IsMoving);
        Assert.True(Find(770).Resting.IsEmpty || Find(770).Resting.Right < 60);
    }

    [Fact]
    public void A_blinking_cursor_is_read_only_once()
    {
        ReadAll();
        var cursor = Screen(new PixelRect(50, 20, 1, 18));
        _map.Look(cursor, Ms(500));
        Assert.False(Find(700).Resting.IsEmpty);
        _map.MarkRead(cursor, Page);
        for (var time = 1000; time < 5000; time += 1000)
        {
            _map.Look(Screen(), Ms(time));
            Assert.Equal(default, Find(time + 400));
            _map.Look(cursor, Ms(time + 500));
            Assert.Equal(default, Find(time + 900));
        }
    }

    [Fact]
    public void Where_emphasis_is_gone_it_is_read_again()
    {
        ReadAll();
        _map.Forget(new PixelRect(20, 20, 5, 5));
        Assert.Equal(new PixelRect(16, 16, 16, 16), Find(1000).Resting);
    }

    [Fact]
    public void A_picture_of_a_few_rows_counts_only_for_these()
    {
        _map.Look(Screen(), Ms(0));
        _map.MarkRead(Screen().Crop(new PixelRect(0, 0, 200, 64)), Page);
        Assert.Equal(new PixelRect(0, 64, 200, 36), Find(1000).Resting);
    }

    [Fact]
    public void Another_size_makes_everything_new()
    {
        ReadAll();
        _map.Look(new Canvas(new PixelRect(0, 0, 210, 100), new Rgb(255, 255, 255)).ToImage(), Ms(100));
        Assert.Equal(210, _map.FindUnread(Ms(300), new PixelRect(0, 0, 500, 500), []).Resting.Width);
    }
}
