using BoldingText.Core.Formatting;
using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;
using BoldingText.Core.Layout;
using BoldingText.Core.Recognition;
using Canvas = BoldingText.Core.Tests.PageLayoutTests.Canvas;

namespace BoldingText.Core.Tests;

public class RecognitionDecisionTests
{
    private const string Browser = "Chrome_WidgetWin_1";

    [Theory]
    [InlineData(TextSearchOutcome.NoElement, 1, "Any", true)]
    [InlineData(TextSearchOutcome.Empty, 1, "Any", true)]
    [InlineData(TextSearchOutcome.Empty, 0, "Any", false)]
    [InlineData(TextSearchOutcome.NoElement, 5, Browser, false)] // Still preparing its page.
    [InlineData(TextSearchOutcome.Empty, 5, "MozillaWindowClass", false)]
    [InlineData(TextSearchOutcome.NoElement, 6, Browser, true)]
    [InlineData(TextSearchOutcome.Found, 100, "Any", false)]
    [InlineData(TextSearchOutcome.NotMatched, 1, "Any", true)]
    [InlineData(TextSearchOutcome.Failed, 1, "Any", true)]
    public void Takes_over_whenever_the_program_does_not_deliver(
        TextSearchOutcome outcome, int seconds, string windowClass, bool expected) => Assert.Equal(
            expected, RecognitionDecision.ShouldRecognize(outcome, TimeSpan.FromSeconds(seconds), windowClass));
}

public class RecognizedLineTests
{
    private static RecognizedWord Word(string text, double left, double top) => new(text, new PixelRect(left, top, text.Length * 8, 12));

    [Fact]
    public void Groups_words_by_place_and_keeps_columns_apart()
    {
        var lines = RecognizedLine.Group(
        [
            Word("right", 300, 11), Word("two", 100, 30), Word("quick", 100, 12), Word("column", 350, 10), Word("The", 70, 10), Word("Line", 60, 30),
        ]);
        Assert.Equal(
            ["The quick", "right column", "Line two"],
            lines.Select(line => string.Join(' ', line.Words.Select(word => word.Text))));
        Assert.Equal(new PixelRect(70, 10, 70, 14), lines[0].Bounds);
    }

    [Fact]
    public void Does_not_show_the_text() =>
        Assert.DoesNotContain("quick", $"{Word("quick", 0, 0)} {RecognizedLine.Group([Word("quick", 0, 0)])[0]}", StringComparison.Ordinal);
}

/// <summary>Lets a perfect recognition find words that a block font has drawn.</summary>
public class RecognizedLayoutTests
{
    private static readonly Rgb White = new(255, 255, 255);
    private static readonly Rgb Black = new(0, 0, 0);
    private static readonly PixelRect Page = new(50, 30, 600, 200);

    private readonly Canvas _canvas = new(Page, White);
    private readonly List<RecognizedWord> _words = [];

    private void Draw(string text, double top = 50, Rgb? color = null)
    {
        var line = _canvas.Draw(text, 70, top, color ?? Black, 0);
        var x = line.Left;
        foreach (var word in text.Split(' '))
        {
            // Recognised places are not exact.
            _words.Add(new RecognizedWord(word, new PixelRect(x - 0.7, top + 1.4, (word.Length * 10) + 1, 17)));
            x += (word.Length + 1) * 10;
        }
    }

    private RecognizedScene Arrange(
        IReadOnlyList<PixelRect>? covered = null, int percent = 40, int weight = 700) =>
        RecognizedLayout.Arrange(
            _words, _canvas.ToImage(), covered ?? [], new EmphasisOptions { Percent = percent }, weight);

    [Fact]
    public void Thickens_exactly_the_first_letters()
    {
        Draw("quick brown");
        var scene = Arrange();
        Assert.Equal((2, 2), (scene.Report.Shown, scene.Report.Total));

        // 40 percent of five letters are two, of 10 pixels each without the edges, and up to two pixels more.
        Assert.Equal([71, 131], Patches(scene).Select(patch => patch.Area.Left));
        Assert.All(Patches(scene), patch => Assert.InRange(patch.Area.Width, 19, 20));
    }

    [Fact]
    public void Longer_and_heavier_means_more_ink()
    {
        Draw("quick brown fox");
        long last = 0;
        foreach (var (percent, weight) in new[] { (20, 700), (40, 700), (60, 700), (100, 700), (100, 900) })
        {
            var scene = Arrange(percent: percent, weight: weight);
            Assert.Equal(3, scene.Report.Shown);
            Assert.True(Ink(scene) > last, $"{percent} % at {weight}: {Ink(scene)} after {last}");
            last = Ink(scene);
        }

        Assert.True(Ink(Arrange(weight: 600)) < Ink(Arrange(weight: 700)));

        static long Ink(RecognizedScene scene) => Patches(scene).Sum(patch => patch.Pixels.Chunk(4).Sum(pixel => (long)pixel[3]));
    }

    [Fact]
    public void Draws_only_what_is_added_in_the_colour_of_the_text()
    {
        _canvas.Fill(Page, new Rgb(20, 30, 40));
        Draw("light words", color: White);
        var pixels = Patches(Arrange())[0].Pixels.Chunk(4).ToList();
        Assert.Contains(pixels, pixel => pixel is [255, 255, 255, 255]);
        Assert.True(pixels.Count(pixel => pixel is [0, 0, 0, 0]) > pixels.Count / 2);
        Assert.DoesNotContain(pixels, pixel => pixel[3] < pixel[0]); // Colours are multiplied by the opacity.
    }

    [Fact]
    public void Finds_letters_on_a_picture_by_their_own_colour()
    {
        Noise(_canvas, 0);
        Draw("quick brown", color: White);
        var scene = Arrange();
        Assert.Equal((2, 2), (scene.Report.Shown, scene.Report.Total));
        Assert.Equal([71, 131], Patches(scene).Select(patch => patch.Area.Left));
    }

    /// <summary>A picture that is different everywhere and for each seed, and never as light as white.</summary>
    internal static void Noise(Canvas canvas, int seed, PixelRect? area = null)
    {
        var place = area ?? Page;
        for (var y = (int)place.Top; y < place.Bottom; y++)
        {
            for (var x = (int)place.Left; x < place.Right; x++)
            {
                var value = unchecked((uint)((x * 73856093) ^ (y * 19349663) ^ (seed * 83492791)) * 2654435761);
                canvas.Fill(new PixelRect(x, y, 1, 1), new Rgb((byte)((value >> 24) % 150), (byte)((value >> 16) % 150), (byte)((value >> 8) % 150)));
            }
        }
    }

    private static List<PixelPatch> Patches(RecognizedScene scene) => [.. scene.Words.SelectMany(word => word.Drawing.Patches)];

    [Fact]
    public void Finds_letters_that_touch()
    {
        Draw("quick");
        _canvas.Fill(new PixelRect(71, 60, 48, 1), Black); // Joins all letters.
        Assert.InRange(Assert.Single(Patches(Arrange())).Area.Right, 90, 93);
    }

    [Fact]
    public void Leaves_out_covered_words()
    {
        Draw("one two three four");
        var window = new PixelRect(205, 40, 60, 60); // "four" begins at 210.
        var scene = Arrange([window]);
        Assert.Equal((3, 1), (scene.Report.Shown, scene.Report[SkipReason.Covered]));
        Assert.All(Patches(scene), patch => Assert.True(patch.Area.Intersect(window).IsEmpty));
    }

    [Fact]
    public void Single_letters_are_mostly_symbols()
    {
        Draw("x a");
        Assert.Empty(Arrange().Words);
    }

    [Fact]
    public void Leaves_out_pale_text_numbers_and_cut_words_but_not_gradients()
    {
        Draw("pale", color: new Rgb(200, 200, 200));
        Draw("2026 12:30", 80);
        for (var x = 0; x < 600; x++)
        {
            _canvas.Fill(new PixelRect(Page.Left + x, 105, 1, 30), new Rgb((byte)(x * 255 / 600), 200, 200));
        }

        Draw("gradient", 110);
        _words.Add(new RecognizedWord("cut", new PixelRect(50, 150, 30, 14)));

        var report = Arrange().Report;
        Assert.Equal((1, 2, 1), (report.Shown, report.Total, report[SkipReason.Cut]));
    }

    [Fact]
    public void Leaves_out_a_place_without_letters()
    {
        _words.Add(new RecognizedWord("ghost", new PixelRect(100, 100, 50, 14)));
        Assert.Empty(Arrange().Words);
    }
}

public class RecognitionPictureTests
{
    private static readonly PixelRect Page = new(50, 30, 60, 40);
    private static readonly Rgb Paper = new(250, 250, 240);

    private static RecognitionPicture Create(Canvas canvas, int maximumSide = 10000, params PixelRect[] hidden) =>
        RecognitionPicture.Create(canvas.ToImage(), hidden, maximumSide);

    [Fact]
    public void Recognition_never_sees_what_other_windows_cover()
    {
        var spot = new PixelRect(60, 40, 5, 5);
        var canvas = new Canvas(Page, Paper);
        canvas.Fill(spot, new Rgb(10, 20, 30));
        Assert.Contains(Create(canvas).Pixels.Chunk(4), pixel => pixel is [30, 20, 10, 255]);
        Assert.All(Create(canvas, hidden: spot).Pixels.Chunk(4), pixel => Assert.Equal([240, 250, 250, 255], pixel));
    }

    [Fact]
    public void Leads_back_to_the_screen()
    {
        var picture = Create(new Canvas(Page, Paper));
        Assert.Equal((120, 80), (picture.Width, picture.Height));
        Assert.Equal(new PixelRect(60, 35, 10, 5), picture.ToScreen(new PixelRect(20, 10, 20, 10)));
    }

    [Fact]
    public void Blends_between_pixels()
    {
        var canvas = new Canvas(new PixelRect(0, 0, 2, 1), new Rgb(0, 0, 0));
        canvas.Fill(new PixelRect(1, 0, 1, 1), new Rgb(200, 100, 40));
        Assert.Equal([0, 50, 150, 200], Create(canvas).Pixels.Chunk(4).Take(4).Select(pixel => (int)pixel[2]));
    }

    [Fact]
    public void Stays_within_the_size_recognition_accepts()
    {
        var picture = Create(new Canvas(Page, Paper), 30);
        Assert.Equal((30, 20), (picture.Width, picture.Height));
        Assert.Equal(Page, picture.ToScreen(new PixelRect(0, 0, 30, 20)));
    }

    [Fact]
    public void Enlarges_very_large_pictures_less()
    {
        var picture = Create(new Canvas(new PixelRect(0, 0, 3840, 2160), Paper));
        Assert.InRange((double)picture.Width * picture.Height, 9e6, 10e6);
    }
}
