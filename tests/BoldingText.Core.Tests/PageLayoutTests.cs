using BoldingText.Core.Capture;
using BoldingText.Core.Formatting;
using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;
using BoldingText.Core.Layout;

namespace BoldingText.Core.Tests;

/// <summary>Draws lines with a simple block font into a picture and lets the layout find them again.</summary>
public class PageLayoutTests
{
    private const double Size = 20;
    private static readonly Rgb White = new(255, 255, 255);
    private static readonly Rgb Black = new(0, 0, 0);
    private static readonly PixelRect Page = new(50, 30, 600, 200);
    private static readonly ReportedLook Look = new("Block", 15, 400, false, false, Black);

    private readonly Canvas _canvas = new(Page, White);

    private PageScene Arrange(
        IReadOnlyList<TextRun> runs, IReadOnlyList<PixelRect>? covered = null, IReadOnlyList<PixelRect>? secret = null,
        PixelRect caret = default,
        int percent = EmphasisOptions.DefaultPercent,
        double boldness = 0.2) =>
        PageLayout.Arrange(
            new PageContent(new PageState(Page, []), runs, secret ?? [], new PageMarks(Page, [])),
            _canvas.ToImage(),
            covered ?? [],
            caret,
            1,
            new EmphasisOptions { Percent = percent },
            new BlockFont(boldness));

    private TextRun Draw(string text, double top = 50, Rgb? color = null, double extraSpace = 0, ReportedLook? look = null) =>
        new(text, _canvas.Draw(text, 70, top, color ?? Black, extraSpace), look ?? Look);

    [Fact]
    public void Finds_every_word_exactly()
    {
        var scene = Arrange([Draw("The quick, brown fox")]);

        Assert.Equal(["The", "quick,", "brown", "fox"], scene.Chunks.Select(chunk => chunk.Text));
        Assert.Equal(4, scene.Report.Shown);
        Assert.Equal(4, scene.Report.Total);
        Assert.Equal([70, 110, 180, 240], scene.Chunks.Select(chunk => Math.Round(chunk.Left)));
        Assert.All(scene.Chunks, chunk => Assert.Equal(66, chunk.Baseline));
        Assert.All(scene.Chunks, chunk => Assert.InRange(chunk.HorizontalScale, 0.7, 1));
        Assert.All(scene.Chunks, chunk => Assert.Equal((Black, White, Size), (chunk.Foreground, chunk.Background, chunk.Font.Size)));
    }

    [Fact]
    public void Covers_the_original_but_not_its_neighbours()
    {
        var chunk = Arrange([Draw("The quick fox")]).Chunks[1];

        // Letters start one pixel inside their cell and end one before its end.
        Assert.Equal(110, chunk.Mask.Left);
        Assert.Equal(160, chunk.Mask.Right);
    }

    [Fact]
    public void Follows_stretched_spaces() =>
        Assert.Equal(4, Arrange([Draw("The quick brown fox", extraSpace: 9)]).Report.Shown);

    [Fact]
    public void Keeps_words_with_several_beginnings_together()
    {
        var chunk = Assert.Single(Arrange([Draw("E-Mail-Adresse")]).Chunks);
        Assert.Equal([0, 2, 7], chunk.Words.Select(word => word.Start));
    }

    [Fact]
    public void Keeps_the_original_if_the_text_is_not_what_is_on_screen()
    {
        var run = Draw("The quick brown fox") with { Text = "Other text entirely, longer words" };
        var scene = Arrange([run]);
        Assert.Empty(scene.Chunks);
        Assert.Equal(5, scene.Report.Total);
    }

    [Fact]
    public void Goes_on_after_a_word_that_was_not_found()
    {
        var run = Draw("The quick brown fox");
        _canvas.Fill(new PixelRect(175, 64, 10, 10), Black); // A mark below "brown".
        var scene = Arrange([run]);

        Assert.Equal(["The", "quick", "fox"], scene.Chunks.Select(chunk => chunk.Text));
        Assert.Equal(1, scene.Report[SkipReason.Place]);
    }

    [Theory]
    [InlineData(0)] // Monospaced fonts such as Consolas: bold is not wider at all.
    [InlineData(0.08)]
    [InlineData(0.35)]
    [InlineData(0.8)]
    public void A_longer_emphasis_never_leads_to_fewer_words(double boldness)
    {
        var run = Draw("I will read (quickly) the E-Mail-Adresse, don't worry");
        var words = 0;
        var emphasized = 0;
        for (var percent = EmphasisOptions.MinimumPercent; percent <= EmphasisOptions.MaximumPercent; percent += 5)
        {
            var scene = Arrange([run], percent: percent, boldness: boldness);
            var length = scene.Chunks.Sum(chunk => chunk.Words.Sum(word => word.EmphasisLength));

            Assert.True(scene.Report.Shown >= words, $"{percent} %: {scene.Report.Shown} words instead of {words}");
            Assert.True(length >= emphasized, $"{percent} %: {length} letters instead of {emphasized}");
            Assert.All(scene.Chunks, chunk => Assert.InRange(chunk.HorizontalScale, 0.7, 1));
            (words, emphasized) = (scene.Report.Shown, length);
        }

        Assert.True(words >= 9);
    }

    [Fact]
    public void Shortens_the_emphasis_only_as_far_as_necessary()
    {
        var run = Draw("reading");

        // Seven bold letters would need 1.8 times the width; 0.7 allows for about 1.4 times.
        var chunk = Assert.Single(Arrange([run], percent: 100, boldness: 0.8).Chunks);
        Assert.Equal(3, Assert.Single(chunk.Words).EmphasisLength);

        Assert.Equal(7, Arrange([run], percent: 100).Chunks[0].Words[0].EmphasisLength);
    }

    [Fact]
    public void A_longer_emphasis_still_covers_no_neighbours()
    {
        var scene = Arrange([Draw("The quick brown fox")], percent: 100, boldness: 0.35);
        Assert.Equal(4, scene.Chunks.Count);
        for (var i = 1; i < scene.Chunks.Count; i++)
        {
            Assert.True(scene.Chunks[i - 1].Mask.Right <= scene.Chunks[i].Mask.Left);
        }
    }

    [Fact]
    public void Finds_the_word_behind_the_text_cursor()
    {
        // As high as the line and directly before the first letter.
        var run = Draw("The quick brown fox");
        var caret = new PixelRect(70, 50, 1, 22);
        _canvas.Fill(caret, Black);

        var without = Arrange([run]);
        Assert.Equal(1, without.Report[SkipReason.Place]);
        Assert.StartsWith("word 1 of the line at", without.Report.FirstMissed, StringComparison.Ordinal);

        var with = Arrange([run], caret: caret);
        Assert.Equal(4, with.Report.Shown);
        Assert.Null(with.Report.FirstMissed);
    }

    [Fact]
    public void Uses_the_real_colour_if_the_program_reports_a_wrong_one()
    {
        _canvas.Fill(Page, new Rgb(30, 30, 30));
        var light = new Rgb(220, 220, 220);
        var chunk = Arrange([Draw("light text", color: light)]).Chunks[0];
        Assert.Equal((light, new Rgb(30, 30, 30)), (chunk.Foreground, chunk.Background));
    }

    [Fact]
    public void Keeps_the_original_on_pictures_and_pale_text()
    {
        for (var x = 0; x < 600; x++)
        {
            _canvas.Fill(new PixelRect(Page.Left + x, 30, 1, 50), new Rgb((byte)(x * 255 / 600), 200, 200));
        }

        var scene = Arrange([Draw("On a gradient"), Draw("Too pale", 120, new Rgb(200, 200, 200), look: Look with { Foreground = null })]);
        Assert.Empty(scene.Chunks);
        Assert.Equal(5, scene.Report[SkipReason.Color]);
    }

    [Fact]
    public void Keeps_selected_words()
    {
        var run = Draw("one two three four five six");
        _canvas.Fill(new PixelRect(110, 50, 30, 20), new Rgb(0, 90, 200));
        _canvas.Draw("two", 110, 50, White, 0);
        var scene = Arrange([run]);
        Assert.DoesNotContain(scene.Chunks, chunk => chunk.Text == "two");
        Assert.Contains(scene.Chunks, chunk => chunk.Text == "one");
        Assert.All(scene.Chunks, chunk => Assert.Equal(White, chunk.Background));
    }

    [Fact]
    public void Keeps_bold_underlined_and_unknown_text()
    {
        var scene = Arrange(
        [
            Draw("bold text", 50, look: Look with { Weight = 700 }),
            Draw("underlined", 80, look: Look with { IsUnderlined = true }),
            Draw("unknown", 110) with { Look = null },
            Draw("emoji ☂ café​", 140),
        ]);

        Assert.Equal("emoji", Assert.Single(scene.Chunks).Text);
        Assert.Equal((2, 2), (scene.Report[SkipReason.Bold], scene.Report[SkipReason.Look]));
        Assert.Equal("Look: 2, Bold: 2, Characters: 1", scene.Report.ToString());
    }

    [Fact]
    public void Leaves_out_lines_covered_by_another_window()
    {
        var scene = Arrange([Draw("covered line"), Draw("free line", 100)], [new PixelRect(0, 0, 300, 60)]);
        Assert.Equal(["free", "line"], scene.Chunks.Select(chunk => chunk.Text));
        Assert.Equal(2, scene.Report[SkipReason.Covered]);
        Assert.False(scene.Report.LooksUnfinished);
    }

    [Theory]
    [InlineData(180, 1000, "The quick")] // The right end: "brown" begins at 170.
    [InlineData(185, 1000, "The quick")]
    [InlineData(0, 112, "brown fox jumps")] // The left end: "quick" begins at 110.
    [InlineData(167, 200, "The quick fox jumps")] // The middle.
    [InlineData(160, 200, "The fox jumps")] // "quick" ends right at the window: it could go on below it.
    [InlineData(0, 1000, "")]
    public void Emphasises_the_visible_part_of_a_covered_line(double left, double right, string expected)
    {
        var run = Draw("The quick brown fox jumps");
        var window = new PixelRect(left, 40, right - left, 60);
        _canvas.Fill(window.Intersect(Page), new Rgb(90, 20, 20));
        var scene = Arrange([run], [window]);

        Assert.Equal(expected, string.Join(' ', scene.Chunks.Select(chunk => chunk.Text)));
        Assert.Equal(5, scene.Report.Total);
        Assert.Equal(5 - scene.Report.Shown, scene.Report[SkipReason.Covered]);
        Assert.All(scene.Chunks, chunk => Assert.True(chunk.Mask.Intersect(window).IsEmpty));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)] // Justified: the spaces are wider than the font says.
    public void Never_draws_on_another_window_wherever_it_lies(double extraSpace)
    {
        for (var left = 60; left < 420; left += 3)
        {
            var canvas = new Canvas(Page, White);
            const string text = "The quick brown fox jumps over it";
            var run = new TextRun(text, canvas.Draw(text, 70, 50, Black, extraSpace), Look);
            var window = new PixelRect(left, 55, 83, 5);
            canvas.Fill(window, new Rgb(0, 0, 0));
            PageScene Find(IReadOnlyList<PixelRect> covered) => PageLayout.Arrange(
                new PageContent(new PageState(Page, []), [run], [], new PageMarks(Page, [])),
                canvas.ToImage(), covered, default, 1, EmphasisOptions.Default, new BlockFont());
            var all = new Canvas(Page, White);
            all.Draw(text, 70, 50, Black, extraSpace);
            var places = PageLayout.Arrange(
                new PageContent(new PageState(Page, []), [run], [], new PageMarks(Page, [])),
                all.ToImage(), [], default, 1, EmphasisOptions.Default, new BlockFont()).Chunks.ToDictionary(chunk => chunk.Text, chunk => chunk.Left);

            var scene = Find([window]);
            Assert.InRange(scene.Report.Shown, 3, 7);
            Assert.All(scene.Chunks, chunk =>
            {
                Assert.True(chunk.Mask.Intersect(window).IsEmpty);

                // The right word in the right place, not its neighbour.
                Assert.Equal(places[chunk.Text], chunk.Left, 6);
            });
        }
    }

    [Fact]
    public void Uses_no_colours_of_the_covering_window()
    {
        // Most of the line lies below a dark window with light text. Only what is left counts.
        var run = Draw("one two three four five six seven eight");
        var window = new PixelRect(150, 30, 500, 60);
        _canvas.Fill(window, Black);
        _canvas.Draw("light words of another", 160, 50, White, 0);

        var scene = Arrange([run], [window]);
        Assert.Equal(["one", "two"], scene.Chunks.Select(chunk => chunk.Text));
        Assert.All(scene.Chunks, chunk => Assert.Equal((Black, White), (chunk.Foreground, chunk.Background)));
    }

    [Fact]
    public void Stays_in_the_selected_area()
    {
        var runs = new[] { Draw("The quick brown fox"), Draw("jumps over it", 100) };
        PageScene In(PixelRect? region) => PageLayout.Arrange(
            new PageContent(new PageState(Page, []), runs, [], new PageMarks(Page, [])),
            _canvas.ToImage(), [], default, 1, EmphasisOptions.Default, new BlockFont(), region);

        // Cuts through "brown", which starts at 170.
        var scene = In(new PixelRect(0, 0, 190, 90));
        Assert.Equal(["The", "quick"], scene.Chunks.Select(chunk => chunk.Text));
        Assert.Equal((2, 2, 5), (scene.Report.Shown, scene.Report.Total, scene.Report[SkipReason.Outside]));
        Assert.Equal(0, In(new PixelRect(400, 0, 100, 90)).Report.Total);
        Assert.Equal(7, In(null).Report.Shown);
    }

    [Fact]
    public void Erases_the_pixels_of_password_fields()
    {
        // Even if a program claimed that there is readable text right there, nothing would be found.
        var run = Draw("secret");
        Assert.Empty(Arrange([run], secret: [run.Bounds]).Chunks);
    }

    [Fact]
    public void Extends_low_lines_but_not_into_the_next()
    {
        // Win32 edit controls report the font size as the height, which cuts off descenders.
        var first = Draw("gypsy jumping", 50);
        var second = Draw("gypsy jumping", 73);
        var scene = Arrange(
        [
            first with { Bounds = first.Bounds with { Height = 17 } },
            second with { Bounds = second.Bounds with { Height = 17 } },
        ]);
        Assert.Equal(4, scene.Report.Shown);
    }

    [Fact]
    public void Works_when_the_program_ignores_the_scale()
    {
        // 150 percent: the text is drawn with 20 pixels, the program reports 10 or 15 points.
        foreach (var points in new[] { 10.0, 15.0 })
        {
            var run = Draw("The quick brown fox", look: Look with { FontPoints = points });
            var scene = PageLayout.Arrange(
                new PageContent(new PageState(Page, []), [run], [], new PageMarks(Page, [])),
                _canvas.ToImage(),
                [],
                default,
                1.5,
                EmphasisOptions.Default,
                new BlockFont());
            Assert.Equal(4, scene.Report.Shown);
            Assert.All(scene.Chunks, chunk => Assert.Equal(Size, chunk.Font.Size, 9));
        }
    }

    [Fact]
    public void One_line_with_the_text_of_a_whole_paragraph_does_not_spoil_the_others()
    {
        // Browsers report no place for lines out of view. What is left looks like one line with far too much text.
        var visible = Draw("only this line is in view", 140);
        var scene = Arrange(
        [
            Draw("The quick brown fox jumps", 50),
            Draw("over the lazy dog again", 80),
            visible with { Text = string.Join(' ', Enumerable.Repeat(visible.Text, 6)) },
        ]);

        Assert.True(scene.Report.Shown >= 10);
        Assert.Equal(0, scene.Report[SkipReason.Font]);
        Assert.Contains("used with 20.00 px", Assert.Single(scene.Report.Fonts), StringComparison.Ordinal);
    }

    [Fact]
    public void Lines_cut_off_at_the_edge_do_not_count()
    {
        var whole = Draw("a whole line here", 50);
        var cut = Draw("cut off at the edge", 205);
        var scene = Arrange([whole, cut with { Bounds = cut.Bounds with { Top = 224, Height = 6 } }]);

        Assert.Equal((4, 4), (scene.Report.Shown, scene.Report.Total));
        Assert.Equal(5, scene.Report[SkipReason.Cut]);
    }

    [Fact]
    public void A_low_line_inside_the_page_still_counts()
    {
        var run = Draw("low line inside the page", 100);
        var scene = Arrange([Draw("a whole line here", 50), run with { Bounds = run.Bounds with { Height = 6 } }]);
        Assert.Equal(9, scene.Report.Total);
    }

    [Fact]
    public void Says_what_was_measured_in_a_line_that_was_rejected()
    {
        var pale = new Rgb(200, 200, 200);
        var report = Arrange([Draw("Too pale", 120, pale, look: Look with { Foreground = pale })]).Report;

        var problem = Assert.Single(report.Problems);
        Assert.StartsWith("Color 2: line at", problem, StringComparison.Ordinal);
        Assert.Contains("background #FFFFFF fills", problem, StringComparison.Ordinal);
        Assert.Contains("strongest #C8C8C8, contrast 55 (needs 80), reported #C8C8C8", problem, StringComparison.Ordinal);
        Assert.DoesNotContain("pale", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Says_why_a_font_was_rejected()
    {
        var run = Draw("The quick brown fox");
        var scene = Arrange([run with { Bounds = run.Bounds with { Width = 90 } }]);

        var report = Assert.Single(scene.Report.Fonts);
        Assert.Contains("Block, 15 pt", report, StringComparison.Ordinal);
        Assert.Contains("by width 9.5 px", report, StringComparison.Ordinal);
        Assert.EndsWith("rejected", report, StringComparison.Ordinal);
        Assert.DoesNotContain("quick", report, StringComparison.Ordinal);
    }

    [Fact]
    public void Ignores_letters_of_the_text_before_that_reach_into_the_line()
    {
        // As after italic text: the line starts with a space, and the last letter before leans into it.
        var run = Draw(" too much");
        _canvas.Fill(new PixelRect(69, 52, 3, 14), Black);

        Assert.Equal(["too", "much"], Arrange([run]).Chunks.Select(chunk => chunk.Text));
    }

    [Fact]
    public void Measures_the_size_if_the_reported_one_is_wrong()
    {
        var scene = Arrange([Draw("The quick brown fox", look: Look with { FontPoints = 99 })]);
        Assert.Equal(4, scene.Report.Shown);
        Assert.Equal(Size, scene.Chunks[0].Font.Size, 6);
    }

    [Fact]
    public void Replaces_a_missing_font_only_if_the_lines_are_exactly_as_long()
    {
        Assert.Equal("Arial", Arrange([Draw("The quick brown fox", look: Look with { FontName = "Web font" })]).Chunks[0].Font.Name);

        var wider = Draw("The quick brown fox", look: Look with { FontName = "Web font", FontPoints = 14 });
        Assert.Equal(4, Arrange([wider]).Report[SkipReason.Font]);
    }

    [Fact]
    public void Notices_a_picture_taken_too_early()
    {
        var run = Draw("one two three four five");
        _canvas.Fill(Page, White);
        Assert.True(Arrange([run]).Report.LooksUnfinished);
    }

    [Fact]
    public void Accepts_the_paler_pixels_of_thin_letters()
    {
        Assert.True(TextColors.IsPlausible(new Rgb(110, 110, 110), White, Black));
        Assert.True(TextColors.IsPlausible(new Rgb(70, 60, 245), White, new Rgb(0, 0, 238)));
        Assert.False(TextColors.IsPlausible(new Rgb(200, 0, 0), White, new Rgb(0, 0, 238)));
        Assert.False(TextColors.IsPlausible(new Rgb(220, 220, 220), White, Black));
    }

    [Fact]
    public void Reads_colours_in_the_windows_order() =>
        Assert.Equal(new Rgb(1, 2, 3), Rgb.FromColorRef(0x00030201));

    /// <summary>
    /// Every character is a cell of half the font size with a frame inside; "gjpqy," reach below the baseline.
    /// </summary>
    internal sealed class BlockFont(double boldness = 0.2) : IPageMeasurer
    {
        public static double Bottom(string text, double size) => text.IndexOfAny([.. "gjpqy,"]) >= 0 ? size * 0.2 : 0;

        public bool HasFont(string name) => name is "Block" or "Arial";

        public double GetLineHeight(TextFont font) => font.Size * 1.1;

        public TextMetrics Measure(string text, IReadOnlyList<EmphasizedWord> words, TextFont font)
        {
            var bold = words.Sum(word => word.EmphasisLength);
            var advance = (text.Length + (bold * boldness)) * font.Size / 2;
            return new TextMetrics(advance, 1, advance - 1, -font.Size * 0.7, Bottom(text, font.Size));
        }
    }

    internal sealed class Canvas(PixelRect bounds, Rgb background)
    {
        private readonly Rgb[] _pixels = [.. Enumerable.Repeat(background, (int)(bounds.Width * bounds.Height))];

        public void Fill(PixelRect area, Rgb color)
        {
            for (var y = (int)area.Top; y < (int)area.Bottom; y++)
            {
                for (var x = (int)area.Left; x < (int)area.Right; x++)
                {
                    _pixels[((y - (int)bounds.Top) * (int)bounds.Width) + x - (int)bounds.Left] = color;
                }
            }
        }

        public PixelRect Draw(string text, double left, double top, Rgb color, double extraSpace)
        {
            var x = left;
            foreach (var character in text)
            {
                if (character == ' ')
                {
                    x += extraSpace;
                }
                else
                {
                    var bottom = BlockFont.Bottom(character.ToString(), Size);
                    var (width, height) = ((Size / 2) - 2, (Size * 0.7) + bottom);
                    Fill(new PixelRect(x + 1, top + 2, 2, height), color);
                    Fill(new PixelRect(x + width - 1, top + 2, 2, height), color);
                    Fill(new PixelRect(x + 1, top + 2, width, 2), color);
                    Fill(new PixelRect(x + 1, top + height, width, 2), color);
                }

                x += Size / 2;
            }

            return new PixelRect(left, top, x - left, Size * 1.1);
        }

        public ScreenImage ToImage()
        {
            var bytes = new byte[_pixels.Length * 4];
            for (var i = 0; i < _pixels.Length; i++)
            {
                (bytes[i * 4], bytes[(i * 4) + 1], bytes[(i * 4) + 2]) = (_pixels[i].B, _pixels[i].G, _pixels[i].R);
            }

            return new ScreenImage((int)bounds.Left, (int)bounds.Top, (int)bounds.Width, (int)bounds.Height, bytes);
        }
    }
}
