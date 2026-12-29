using BoldingText.Core.Formatting;
using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;
using BoldingText.Core.Layout;
using BoldingText.Core.Tracking;
using Canvas = BoldingText.Core.Tests.PageLayoutTests.Canvas;

namespace BoldingText.Core.Tests;

/// <summary>
/// A page like the one of the start test: paragraphs that repeat the same sentences, one of them light on dark, below a bar
/// that does not move. Scrolling in a browser goes over several pictures, and most of the lines can leave the view at once.
/// </summary>
public class ScrollingTests
{
    internal const int Width = 700, Height = 520, Bar = 60, Tall = 2400;
    private static readonly Rgb White = new(255, 255, 255), Ink = new(26, 26, 26), Dark = new(32, 40, 48), Light = new(230, 230, 230);

    private static readonly string[] Sentences =
    [
        "At five the harbour belongs to the gulls and the first boats come back.",
        "Nobody hurries while the crates are passed from hand to hand and counted twice.",
        "Zwischen Gleis sieben und der alten Halle liegt ein Garten, den kaum jemand kennt.",
        "She does not need the notebook, but it is easier to think with a pencil.",
        "Larger plans exist too: in spring there will be a new glass house.",
        "The only sounds are ropes, water and a radio somewhere below deck.",
    ];

    internal static readonly (ScreenImage Image, List<(string Text, int Top, Rgb Color)> Lines) Page = Make();

    private static (ScreenImage, List<(string, int, Rgb)>) Make()
    {
        var canvas = new Canvas(new PixelRect(0, 0, Width, Tall), White) { HasDistinctLetters = true };
        var lines = new List<(string Text, int Top, Rgb Color)>();
        var y = 16;
        for (var p = 0; y < Tall - 300; p++)
        {
            var isDark = p == 2;
            var words = string.Join(' ', Enumerable.Range(p, isDark ? 2 : 4).Select(i => Sentences[i % 6])).Split(' ');
            var begin = lines.Count;
            var top = y;
            y += isDark ? 8 : 0;
            var line = string.Empty;
            foreach (var word in words.Append(null))
            {
                if (word is null || line.Length + word.Length > 62)
                {
                    lines.Add((line, y, isDark ? Light : Ink));
                    y += 24;
                    line = string.Empty;
                }

                line += (line.Length > 0 ? " " : string.Empty) + word;
            }

            y += isDark ? 8 : 0;
            if (isDark)
            {
                canvas.Fill(new PixelRect(16, top, Width - 32, y - top), Dark);
            }

            foreach (var (text, at, color) in lines.Skip(begin))
            {
                canvas.Draw(text, 24, at, color, 0);
            }

            y += 10;
        }

        return (canvas.ToImage(), lines);
    }

    /// <summary>The window, scrolled down. Between two rows of pixels, a program mixes both.</summary>
    internal static ScreenImage View(double scrolled)
    {
        var pixels = new byte[Width * Height * 4];
        var (whole, part) = ((int)Math.Floor(scrolled), scrolled - Math.Floor(scrolled));
        for (var row = 0; row < Height; row++)
        {
            var target = pixels.AsSpan(row * Width * 4, Width * 4);
            if (row < Bar)
            {
                target.Fill(200);
                continue;
            }

            Page.Image.GetRow(0, row - Bar + whole, Width).CopyTo(target);
            if (part > 0)
            {
                var next = Page.Image.GetRow(0, row - Bar + whole + 1, Width);
                for (var i = 0; i < target.Length; i++)
                {
                    target[i] = (byte)Math.Round((target[i] * (1 - part)) + (next[i] * part));
                }
            }
        }

        return new ScreenImage(0, 0, Width, Height, pixels);
    }

    internal static IReadOnlyList<ShownWord> Read(int scrolled)
    {
        var image = View(scrolled);
        var runs = Page.Lines.Where(l => l.Top >= scrolled && l.Top + 24 <= scrolled + Height - Bar)
            .Select(l => new Capture.TextRun(l.Text, new PixelRect(24, l.Top - scrolled + Bar, l.Text.Length * 10, 22), new("Block", 15, 400, false, false, l.Color))).ToList();
        return ShownWord.From(PageLayout.Arrange(new Capture.PageContent(new PixelRect(0, Bar, Width, Height - Bar), runs, []), image, [], default, 1, EmphasisOptions.Default, new PageLayoutTests.BlockFont()).Chunks, image);
    }

    /// <summary>
    /// How many words that were in view before and still are have no emphasis. The same text can stand in several lines, and
    /// then it does not matter which of them the emphasis comes from.
    /// </summary>
    private static int CountMissing(IReadOnlyList<ShownWord> words, IReadOnlyList<ShownWord> shown, int distance)
    {
        var view = new PixelRect(0, Bar, Width, Height - Bar);
        return words
            .Select(word => word with { Y = -distance })
            .Where(word => word.Zone.Top >= view.Top && word.Zone.Bottom <= view.Bottom)
            .Count(word => !shown.Any(other => other.Area.Intersect(word.Area) is { Width: > 3, Height: > 3 }));
    }

    /// <summary>Looks at one picture after the other, 50 ms apart, as the app does.</summary>
    private static IReadOnlyList<ShownWord> Watch(IReadOnlyList<ShownWord> words, int start, params double[] scrolled)
    {
        var (memory, before, time) = (new WordMemory(), View(start), TimeSpan.Zero);
        foreach (var now in scrolled.Select(View))
        {
            time += TimeSpan.FromMilliseconds(50);
            words = memory.Follow(words, now, [], before, time).Words;
            before = now;
        }

        // On an empty place, words may stay a little longer.
        Assert.All(words, word => Assert.True(
            word.Print.Matches(before, word.X, word.Y) || word.Print.IsEmptyIn(before, word.X, word.Y)));
        return words;
    }

    [Theory]
    [InlineData(0, 17)]
    [InlineData(0, 100)]
    [InlineData(0, 200)]
    [InlineData(0, 280)]
    [InlineData(0, 333)]
    [InlineData(0, 420)] // Only the last line is left.
    [InlineData(200, 262)]
    [InlineData(200, -150)]
    public void Every_line_that_stays_in_view_keeps_its_emphasis(int start, int distance)
    {
        var words = Read(start);
        Assert.InRange(words.Count, 150, 200);
        Assert.Equal(0, CountMissing(words, Watch(words, start, start + distance), distance));
    }

    [Theory]
    [InlineData(0, 200, 0.1)]
    [InlineData(200, 280, 0.4)]
    [InlineData(200, 280, 0.9)]
    [InlineData(0, 320, 0.9)] // A single word is lost a picture later than the others.
    [InlineData(0, 400, 0.1)] // Some words fit another line with the same text, far from where the page has gone.
    [InlineData(200, 400, 0.1)]
    [InlineData(200, 400, 0.9)]
    public void Pictures_between_two_places_cost_nothing_once_the_text_rests(int start, int distance, double way)
    {
        // Between two rows of pixels, letters are blurred, and hardly any word looks as before.
        var words = Read(start);
        var shown = Watch(words, start, start + Math.Floor(distance * way) + 0.5, start + distance);
        Assert.Equal(0, CountMissing(words, shown, distance));
    }

    [Fact]
    public void Smooth_scrolling_with_growing_and_shrinking_steps_loses_nothing()
    {
        var words = Read(0);
        Assert.Equal(0, CountMissing(words, Watch(words, 0, 3, 14, 41, 95, 160, 214, 251, 271, 279, 280), 280));
    }
}
