using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;
using BoldingText.Core.Tracking;
using Canvas = BoldingText.Core.Tests.PageLayoutTests.Canvas;

namespace BoldingText.Core.Tests;

/// <summary>
/// Emphasis that stays although its text has gone. Uses the pages of <see cref="WordFollowerTests"/>: a fast scroll leads to
/// a page on which no word can be found again, so nothing tells how far the old ones have moved.
/// </summary>
public class StuckWordTests
{
    private static readonly Rgb White = new(255, 255, 255);
    private static readonly Rgb Ink = new(40, 60, 90);
    private static readonly PixelRect Page = new(0, 0, 500, 300);

    /// <summary>
    /// The rectangle of a window beside the text, as Windows tells it: with an invisible border through which the page can
    /// be seen. The page goes on being visible in the whole picture.
    /// </summary>
    private static readonly PixelRect SeeThrough = new(0, 100, 75, 200);

    private static ScreenImage Next()
    {
        var canvas = new Canvas(Page, White) { HasDistinctLetters = true };
        for (var i = 0; i < 9; i++)
        {
            canvas.Draw("ZZZZZZZ XXXXXXXXXXXX YYYY", 25, 14 + (i * 30), Ink, 3);
        }

        return canvas.ToImage();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void After_a_fast_scroll_nothing_stays_below_a_window_that_can_be_seen_through(bool exact)
    {
        var (memory, before) = (new WordMemory(), WordFollowerTests.Draw().ToImage());
        var words = WordFollowerTests.ReadPage(exact);
        words = memory.Follow(words, before, [SeeThrough], null, TimeSpan.Zero).Words;
        Assert.Contains(words, word => !word.Area.Intersect(SeeThrough).IsEmpty);

        for (var time = 50; time <= 5000; time += 50)
        {
            var now = Next();
            words = memory.Follow(words, now, [SeeThrough], before, TimeSpan.FromMilliseconds(time)).Words;
            before = now;
        }

        Assert.Empty(words);
    }

    [Fact]
    public void Recognised_words_go_when_an_area_in_the_colour_of_their_letters_comes_to_their_place()
    {
        // As when a dark picture is scrolled below dark text, or a white part of the page below white text.
        var words = WordFollowerTests.ReadPage(exact: false);
        Assert.Empty(WordFollower.Follow(words, new Canvas(Page, new Rgb(0, 0, 0)).ToImage(), []).Words);
    }

    [Fact]
    public void Thin_letters_are_not_found_on_an_empty_place()
    {
        // Few pixels of small, thin text have the full colour; here three in each letter.
        var canvas = new Canvas(Page, White);
        for (var letter = 0; letter < 4; letter++)
        {
            for (var row = 0; row < 3; row++)
            {
                canvas.Fill(new PixelRect(41 + (letter * 7), 42 + (row * 3), 1, 1), Ink);
            }
        }

        var print = WordPrint.Take(canvas.ToImage(), new PixelRect(40, 40, 28, 14), Ink, White, needsBackground: true)!;
        Assert.True(print.Matches(canvas.ToImage(), 0, 0));
        Assert.False(print.Matches(new Canvas(Page, White).ToImage(), 0, 0));
    }

    [Fact]
    public void A_menu_that_opens_for_a_moment_costs_nothing_below_it()
    {
        var (memory, before) = (new WordMemory(), WordFollowerTests.Draw().ToImage());
        var words = WordFollowerTests.ReadPage(exact: true);
        memory.Follow(words, before, [], null, TimeSpan.Zero);
        var menu = WordFollowerTests.Draw();
        menu.Fill(SeeThrough, Ink);
        for (var time = 50; time < 1000; time += 50)
        {
            Assert.Same(words, memory.Follow(words, menu.ToImage(), [SeeThrough], before, TimeSpan.FromMilliseconds(time)).Words);
            before = menu.ToImage();
        }
    }

    [Fact]
    public void Words_below_a_window_are_there_again_with_the_first_picture_after_it_even_after_minutes()
    {
        var (memory, page) = (new WordMemory(), WordFollowerTests.Draw().ToImage());
        var all = WordFollowerTests.ReadPage(exact: true);
        memory.Follow(all, page, [], null, TimeSpan.Zero);
        var canvas = WordFollowerTests.Draw();
        canvas.Fill(SeeThrough, Ink);
        var (window, before, words) = (canvas.ToImage(), page, all);
        for (var time = 1; time < 120; time++)
        {
            words = memory.Follow(words, window, [SeeThrough], before, TimeSpan.FromSeconds(time)).Words;
            before = window;
        }

        Assert.True(words.Count < all.Count);

        // Windows still counts the place as covered, because menus fade out.
        words = memory.Follow(words, page, [SeeThrough], before, TimeSpan.FromSeconds(120)).Words;
        Assert.Equal(all.Count, words.Count);
    }

    /// <summary>
    /// A page in a browser: it jumps far, shows empty places until it has loaded, exchanges its content like tabs do, and the
    /// readings arrive late and out of order. As soon as it rests, only words may be left that stand there.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Whatever_comes_in_which_order_only_words_that_stand_there_are_left(int seed)
    {
#pragma warning disable CA5394 // Always the same numbers, on purpose.
        var random = new Random(seed);
        var tracker = new PageTracker();
        var (time, scrolled, shown) = (0, 0, 0);
        var readings = new List<ReadWords>();
        PixelRect[] beside = [new(300, 0, 200, ScrollingTests.Height)];
        TrackResult result = null!;
        for (var round = 0; round < 12; round++)
        {
            for (var step = 0; step < 8; step++)
            {
                scrolled = Math.Clamp(scrolled + random.Next(-900, 1000), 0, 1500);
                Look(random.Next(4) == 0 ? Blank() : ScrollingTests.View(scrolled + (random.Next(3) * 0.5)));
                if (random.Next(2) == 0)
                {
                    readings.Add(ReadAt(scrolled));
                }
            }

            // It comes to rest. The old readings arrive now, the latest not last.
            for (var rest = 0; rest < 25; rest++)
            {
                Look(ScrollingTests.View(scrolled));
            }

            readings.Add(ReadAt(scrolled));
            while (readings.Count > 0)
            {
                Look(ScrollingTests.View(scrolled));
            }

            for (var rest = 0; rest < 25; rest++)
            {
                Look(ScrollingTests.View(scrolled));
            }

            Assert.All(result.Words, word => Assert.Contains(ScrollingTests.Page.Lines, line =>
                Math.Abs(line.Top - scrolled + ScrollingTests.Bar - word.Area.Top) < 8
                && line.Text.Contains(word.Drawing.Chunk!.Text, StringComparison.Ordinal)));
            shown += result.Words.Count;
        }

        Assert.True(shown > 1000, $"Only {shown} words were shown, so this test says little.");

        void Look(ScreenImage now)
        {
            time += 50;
            ReadWords? reading = null;
            if (readings.Count > 0 && random.Next(3) == 0)
            {
                var i = random.Next(readings.Count);
                reading = readings[i];
                readings.RemoveAt(i);
            }

            result = tracker.Look(now, beside, TimeSpan.FromMilliseconds(time), reading);
        }

        static ReadWords ReadAt(int scrolled)
        {
            var picture = ScrollingTests.View(scrolled);
            return new ReadWords(ScrollingTests.Read(scrolled), picture, picture.Bounds, picture.Bounds);
        }

        static ScreenImage Blank() =>
            new Canvas(new PixelRect(0, 0, ScrollingTests.Width, ScrollingTests.Height), White).ToImage();
#pragma warning restore CA5394
    }

    [Fact]
    public void Another_tab_leaves_nothing_of_the_old_one_not_even_from_a_reading_that_comes_late()
    {
        var (tracker, old) = (new PageTracker(), ScrollingTests.View(0));
        var reading = new ReadWords(ScrollingTests.Read(0), old, old.Bounds, old.Bounds);
        Assert.NotEmpty(tracker.Look(old, [], TimeSpan.Zero, reading).Words);
        var other = ScrollingTests.View(1200);
        Assert.Equal(0, CountWrong(tracker.Look(other, [], TimeSpan.FromMilliseconds(50))));
        Assert.Equal(0, CountWrong(tracker.Look(other, [], TimeSpan.FromMilliseconds(100), reading)));

        int CountWrong(TrackResult result) => result.Words.Count(word => !word.Print.Matches(other, word.X, word.Y));
    }

    [Fact]
    public void A_smaller_window_leaves_no_words_outside_of_it()
    {
        var (tracker, old) = (new PageTracker(), ScrollingTests.View(0));
        tracker.Look(old, [], TimeSpan.Zero, new ReadWords(ScrollingTests.Read(0), old, old.Bounds, old.Bounds));
        PixelRect[] beside = [new(200, 0, 100, 300)];
        for (var i = 1; i < 60; i++)
        {
            var now = old.Crop(new PixelRect(0, 0, 400 - (Math.Min(i / 10, 3) * 40), 300));
            var words = tracker.Look(now, beside, TimeSpan.FromMilliseconds(i * 50)).Words;
            Assert.NotEmpty(words);
            if (i == 59)
            {
                Assert.All(words, word => Assert.True(now.Bounds.Contains(word.Area)));
            }
        }
    }
}
