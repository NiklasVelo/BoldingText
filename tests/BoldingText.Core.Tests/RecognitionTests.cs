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
    [InlineData(TextSearchOutcome.NoElement, 3, "Any", true)]
    [InlineData(TextSearchOutcome.Empty, 3, "Any", true)]
    [InlineData(TextSearchOutcome.NoElement, 2, "Any", false)] // Input fields are not even accepted yet.
    [InlineData(TextSearchOutcome.Empty, 0, "Any", false)]
    [InlineData(TextSearchOutcome.NoElement, 5, Browser, false)] // Still preparing its page.
    [InlineData(TextSearchOutcome.Empty, 5, "MozillaWindowClass", false)]
    [InlineData(TextSearchOutcome.NoElement, 6, Browser, true)]
    [InlineData(TextSearchOutcome.Found, 100, "Any", false)]
    [InlineData(TextSearchOutcome.Refused, 100, "Any", false)]
    [InlineData(TextSearchOutcome.Failed, 100, "Any", false)]
    public void Takes_over_only_if_the_program_has_no_text(
        TextSearchOutcome outcome, int seconds, string windowClass, bool expected) => Assert.Equal(
            expected, RecognitionDecision.ShouldRecognize(outcome, TimeSpan.FromSeconds(seconds), windowClass));
}

public class SurfaceMapTests
{
    private static readonly PixelRect View = new(0, 0, 400, 300);
    private static readonly Element Label = new(SurfaceKind.Display, null, new PixelRect(10, 10, 200, 20));
    private static readonly Element Password = new(SurfaceKind.Input, true, new PixelRect(10, 50, 200, 20));

    private sealed record Element(SurfaceKind Kind, bool? IsPassword, PixelRect Bounds, params Element[] Children)
    {
        public bool IsOffscreen { get; init; }

        public bool HasFailed { get; init; }

        public SurfaceNode Node => new(Kind, IsPassword, IsOffscreen, Bounds) { HasFailed = HasFailed };
    }

    private static SurfaceMap Collect(params Element[] children) => CollectFrom(null, children);

    private static SurfaceMap CollectFrom(bool? windowAnswer, params Element[] children)
    {
        var window = new Element(SurfaceKind.Container, windowAnswer, View, children);
        return SurfaceMap.Collect(
            window, window.Node, View, element => element.Children, element => element.Node,
            All(window).Where(element => element.IsPassword == true).Select(element => element.Node), () => { });

        static IEnumerable<Element> All(Element element) => element.Children.SelectMany(All).Append(element);
    }

    [Fact]
    public void Reads_labels_but_not_the_password_field_next_to_them()
    {
        var map = Collect(Label, Password);
        Assert.True(map.MayReadAnything);
        Assert.True(map.HasPassword);
        Assert.True(map.Allows(new PixelRect(20, 12, 50, 15)));
        Assert.False(map.Allows(new PixelRect(20, 52, 50, 15)));
        Assert.False(map.Allows(new PixelRect(20, 31, 50, 20))); // Reaches into the field.
    }

    [Fact]
    public void A_field_on_a_picture_is_left_out()
    {
        var picture = new Element(SurfaceKind.Display, null, View);
        var map = Collect(picture, Password);
        Assert.True(map.Allows(new PixelRect(20, 100, 50, 15)));
        Assert.False(map.Allows(new PixelRect(20, 52, 50, 15)));
    }

    [Fact]
    public void Without_any_description_nothing_may_be_read()
    {
        // A window that draws everything itself says nothing about what it shows.
        Assert.False(Collect().MayReadAnything);
        Assert.False(CollectFrom(false).MayReadAnything);
        Assert.False(Collect(new Element(SurfaceKind.Container, null, View)).MayReadAnything);
        Assert.False(Collect(new Element(SurfaceKind.Container, null, View, new Element(SurfaceKind.Container, null, View))).MayReadAnything);
    }

    [Fact]
    public void A_window_without_any_description_can_be_opened_for_an_area()
    {
        var area = new PixelRect(0, 0, 300, 100);
        var pane = new Element(SurfaceKind.Container, null, View);
        foreach (var silent in new[] { Collect(), CollectFrom(false), Collect(pane), Collect(pane with { Children = [pane] }) })
        {
            Assert.True(silent.SaysNothing);
            var open = silent.Open(area);
            Assert.True(open.MayReadAnything);
            Assert.True(open.Allows(new PixelRect(20, 12, 50, 15)));
            Assert.False(open.Allows(new PixelRect(20, 150, 50, 15))); // Outside of the area.
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(null)] // An input field without a clear answer.
    public void Known_fields_stay_out_of_an_opened_area(bool? isPassword)
    {
        var map = Collect(new Element(SurfaceKind.Container, null, View), Password with { IsPassword = isPassword });
        Assert.True(map.SaysNothing);
        var open = map.Open(View);
        Assert.True(open.Allows(new PixelRect(20, 12, 50, 15)));
        Assert.False(open.Allows(new PixelRect(20, 52, 50, 15)));
        Assert.False(open.Allows(new PixelRect(20, 31, 50, 20))); // Reaches into the field.
        Assert.Equal(isPassword == true, open.HasPassword);
    }

    [Fact]
    public void A_description_an_error_or_a_field_without_a_place_is_not_silence()
    {
        var pane = new Element(SurfaceKind.Container, null, View);
        SurfaceMap[] maps =
        [
            Collect(Label),
            Collect(pane, Label),
            Collect(new Element(SurfaceKind.Container, false, View)),
            Collect(pane with { HasFailed = true }),
            Collect(pane with { HasFailed = true, Children = [pane] }),
            Collect(pane, Password with { Bounds = default }),
            Collect([.. Enumerable.Repeat(pane, SurfaceMap.MaximumElements + 1)]),
        ];
        Assert.All(maps, map =>
        {
            Assert.False(map.SaysNothing);
            Assert.Throws<InvalidOperationException>(() => map.Open(View));
        });
    }

    [Fact]
    public void Notices_that_a_silent_window_begins_to_answer_or_fails()
    {
        var pane = new Element(SurfaceKind.Container, null, View);
        Assert.True(Collect(pane).Matches(Collect(pane)));
        Assert.False(Collect(pane).Matches(Collect(pane, Label)));
        Assert.False(Collect(pane).Matches(Collect(pane, Password)));
        Assert.False(Collect(pane).Matches(Collect(pane with { HasFailed = true })));

        // The same place, but now it is known to be a field.
        Assert.False(Collect(pane).Matches(Collect(pane with { Kind = SurfaceKind.Input })));
    }

    [Fact]
    public void Text_beside_the_described_elements_may_not_be_read() =>
        Assert.False(CollectFrom(false, Label).Allows(new PixelRect(20, 100, 50, 15)));

    [Theory]
    [InlineData(SurfaceKind.Input, false, true)]
    [InlineData(SurfaceKind.Input, null, false)]
    [InlineData(SurfaceKind.Input, true, false)]
    [InlineData(SurfaceKind.Container, false, true)]
    [InlineData(SurfaceKind.Container, null, false)]
    [InlineData(SurfaceKind.Display, null, true)]
    [InlineData(SurfaceKind.Display, true, false)]
    public void Only_a_clear_no_makes_doubtful_elements_readable(SurfaceKind kind, bool? isPassword, bool expected)
    {
        var map = Collect(new Element(kind, isPassword, new PixelRect(10, 10, 200, 20)));
        Assert.Equal(expected, map.Allows(new PixelRect(20, 12, 50, 15)));
        Assert.Equal(isPassword == true, map.HasPassword);
    }

    [Fact]
    public void A_doubtful_element_on_a_readable_one_is_left_out()
    {
        var map = Collect(
            new Element(SurfaceKind.Display, null, View), new Element(SurfaceKind.Container, null, new PixelRect(0, 100, 400, 50)));
        Assert.True(map.Allows(new PixelRect(20, 12, 50, 15)));
        Assert.False(map.Allows(new PixelRect(20, 110, 50, 15)));
    }

    [Fact]
    public void A_password_field_without_a_place_rules_out_the_whole_window()
    {
        Assert.False(Collect(Label, Password with { Bounds = default }).MayReadAnything);
        Assert.False(Collect(Label, Password with { Bounds = default }).Allows(new PixelRect(20, 12, 50, 15)));
        Assert.False(Collect(Label, new Element(SurfaceKind.Input, null, default)).MayReadAnything);
        Assert.True(Collect(Label, Password with { Bounds = default, IsOffscreen = true }).MayReadAnything);
    }

    [Fact]
    public void A_field_in_view_counts_even_if_it_claims_to_be_hidden() =>
        Assert.Single(Collect(Label, Password with { IsOffscreen = true }).Protected.Distinct());

    [Fact]
    public void Finds_a_password_field_outside_of_the_element_it_belongs_to()
    {
        var hidden = new Element(SurfaceKind.Container, null, new PixelRect(1000, 0, 10, 10), Password);
        var map = Collect(new Element(SurfaceKind.Display, null, View), hidden);
        Assert.False(map.Allows(new PixelRect(20, 52, 50, 15)));
    }

    [Fact]
    public void Asks_nothing_inside_a_password_field()
    {
        var map = SurfaceMap.Collect(
            0, new SurfaceNode(SurfaceKind.Container, null, false, View), View,
            element => element == 0 ? [1] : throw new InvalidOperationException(),
            _ => Password.Node, [], () => { });
        Assert.True(map.HasPassword);
    }

    [Fact]
    public void Gives_up_if_there_are_too_many_elements()
    {
        var many = Enumerable.Repeat(Label, SurfaceMap.MaximumElements + 1).ToArray();
        Assert.False(Collect(many).MayReadAnything);
    }

    [Fact]
    public void Notices_a_field_that_appears_or_moves()
    {
        var before = Collect(Label);
        Assert.True(before.Matches(Collect(Label)));
        Assert.False(before.Matches(Collect(Label, Password)));
        Assert.False(Collect(Label, Password).Matches(Collect(Label, Password with { Bounds = Password.Bounds.Offset(0, 9) })));
    }
}

public class SilenceDecisionTests
{
    private static readonly PixelRect View = new(0, 0, 400, 300);
    private static readonly SurfaceMap Silent = new([], [View], false, true);
    private static readonly SurfaceMap Described = new([View], [], false, true);

    private static SilenceAccess Decide(
        SurfaceMap? map,
        bool hasArea = true,
        bool isHinted = true,
        bool isAskable = true,
        bool isAnswering = true,
        bool hasSharedText = false,
        string windowClass = "Any") =>
        SilenceDecision.Decide(map, isAskable, isAnswering, hasSharedText, windowClass, hasArea, isHinted);

    [Fact]
    public void A_silent_window_is_read_only_in_an_area_and_after_the_hint()
    {
        Assert.Equal(SilenceAccess.OnlyInArea, Decide(Silent, hasArea: false, isHinted: false));
        Assert.Equal(SilenceAccess.OnlyInArea, Decide(Silent, hasArea: false, isHinted: true));
        Assert.Equal(SilenceAccess.HintFirst, Decide(Silent, isHinted: false));
        Assert.Equal(SilenceAccess.Open, Decide(Silent));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void What_a_window_describes_counts_with_and_without_an_area(bool hasArea, bool isHinted) =>
        Assert.Equal(SilenceAccess.AsDescribed, Decide(Described, hasArea, isHinted));

    [Fact]
    public void Failed_questions_are_never_taken_for_silence()
    {
        Assert.Equal(SilenceAccess.Unclear, Decide(null)); // Asking ended with an error.
        Assert.Equal(SilenceAccess.Unclear, Decide(Silent with { HasFailed = true }));
        Assert.Equal(SilenceAccess.Unclear, Decide(Silent with { IsCertain = false }));
        Assert.Equal(SilenceAccess.Unclear, Decide(Described with { IsCertain = false }));
        Assert.Equal(SilenceAccess.Unclear, Decide(Silent, isAskable: false)); // Runs as administrator.
        Assert.Equal(SilenceAccess.NotAnswering, Decide(Silent, isAnswering: false));
    }

    [Fact]
    public void Programs_that_usually_answer_are_never_taken_for_silent()
    {
        Assert.Equal(SilenceAccess.Unclear, Decide(Silent, hasSharedText: true));
        Assert.Equal(SilenceAccess.Unclear, Decide(Silent, windowClass: "Chrome_WidgetWin_1"));
        Assert.Equal(SilenceAccess.Unclear, Decide(Silent, windowClass: "MozillaWindowClass"));
    }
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
    private static readonly SurfaceMap Open = new([Page], [], false, true);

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
        SurfaceMap? map = null, IReadOnlyList<PixelRect>? covered = null, int percent = 40, int weight = 700) =>
        RecognizedLayout.Arrange(
            _words, _canvas.ToImage(), map ?? Open, covered ?? [], new EmphasisOptions { Percent = percent }, weight);

    [Fact]
    public void Thickens_exactly_the_first_letters()
    {
        Draw("quick brown");
        var scene = Arrange();
        Assert.Equal((2, 2), (scene.Report.Shown, scene.Report.Total));

        // 40 percent of five letters are two, of 10 pixels each without the edges, and up to two pixels more.
        Assert.Equal([71, 131], scene.Patches.Select(patch => patch.Area.Left));
        Assert.All(scene.Patches, patch => Assert.InRange(patch.Area.Width, 19, 20));
        Assert.Single(scene.Lines);
    }

    [Fact]
    public void Longer_and_heavier_means_more_ink()
    {
        Draw("quick brown fox");
        long last = 0;
        foreach (var (percent, weight) in new[] { (20, 700), (40, 700), (60, 700), (100, 700), (100, 900) })
        {
            var scene = Arrange(percent: percent, weight: weight);
            var ink = Ink(scene);
            Assert.Equal(3, scene.Report.Shown);
            Assert.True(ink > last, $"{percent} % at {weight}: {ink} after {last}");
            last = ink;
        }

        Assert.True(Ink(Arrange(weight: 600)) < Ink(Arrange(weight: 700)));

        // Compared with the original in the same place.
        long Ink(RecognizedScene scene)
        {
            var image = _canvas.ToImage();
            return scene.Patches.Sum(patch =>
            {
                long sum = 0;
                for (var i = 0; i < patch.Pixels.Length; i += 4)
                {
                    var (x, y) = ((i / 4) % (int)patch.Area.Width, (i / 4) / (int)patch.Area.Width);
                    var before = image[(int)patch.Area.Left + x, (int)patch.Area.Top + y].R;
                    Assert.True(patch.Pixels[i] <= before, "Ink must only be added.");
                    sum += before - patch.Pixels[i];
                }

                return sum;
            });
        }
    }

    [Fact]
    public void Works_with_light_text_on_dark()
    {
        _canvas.Fill(Page, new Rgb(20, 30, 40));
        Draw("light words", color: White);
        var patch = Arrange().Patches[0];
        Assert.True(patch.Pixels.Chunk(4).Count(pixel => pixel[0] > 200) > 40);
        Assert.Contains(patch.Pixels.Chunk(4), pixel => pixel is [40, 30, 20, 255]);
    }

    [Fact]
    public void Finds_letters_that_touch()
    {
        Draw("quick");
        _canvas.Fill(new PixelRect(71, 60, 48, 1), Black); // Joins all letters.
        Assert.InRange(Assert.Single(Arrange().Patches).Area.Right, 90, 93);
    }

    [Fact]
    public void Leaves_out_protected_and_covered_words()
    {
        Draw("one two three four");
        var secret = new PixelRect(110, 50, 25, 20);
        var window = new PixelRect(205, 40, 60, 60);
        var scene = Arrange(Open with { Protected = [secret] }, [window]);

        // "two" is protected, "four" begins at 210. Protected words do not even count.
        Assert.Equal((2, 3), (scene.Report.Shown, scene.Report.Total));
        Assert.Equal(1, scene.Report[SkipReason.Covered]);
        Assert.All(scene.Patches, patch =>
        {
            Assert.True(patch.Area.Intersect(secret).IsEmpty);
            Assert.True(patch.Area.Intersect(window).IsEmpty);
        });
        Assert.Empty(Arrange(Open with { IsCertain = false }).Patches);
    }

    [Fact]
    public void Leaves_out_pale_text_gradients_numbers_and_cut_words()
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
        Assert.Equal((0, 2, 1), (report.Shown, report.Total, report[SkipReason.Cut]));
    }

    [Fact]
    public void Leaves_out_a_place_without_letters()
    {
        _words.Add(new RecognizedWord("ghost", new PixelRect(100, 100, 50, 14)));
        Assert.Empty(Arrange().Patches);
    }
}

public class RecognitionPictureTests
{
    private static readonly PixelRect Page = new(50, 30, 60, 40);
    private static readonly Rgb Paper = new(250, 250, 240);
    private static readonly Rgb Ink = new(10, 20, 30);

    private static bool Has(RecognitionPicture picture, Rgb color) =>
        picture.Pixels.Chunk(4).Any(pixel => new Rgb(pixel[2], pixel[1], pixel[0]).DistanceTo(color) < 60);

    [Fact]
    public void Recognition_never_sees_what_is_protected_covered_or_not_described()
    {
        var spots = new[] { new PixelRect(60, 40, 5, 5), new PixelRect(75, 40, 5, 5), new PixelRect(95, 40, 5, 5) };
        var canvas = new Canvas(Page, Paper);
        foreach (var spot in spots)
        {
            canvas.Fill(spot, Ink);
        }

        var described = new PixelRect(50, 30, 40, 40);
        RecognitionPicture Create(SurfaceMap map, params PixelRect[] hidden) =>
            RecognitionPicture.Create(canvas.ToImage(), map, hidden, 10000);
        Assert.True(Has(Create(new SurfaceMap([Page], [], false, true)), Ink));
        Assert.False(Has(Create(new SurfaceMap([described], [spots[0].Grow(2)], true, true), spots[1]), Ink));
        Assert.False(Has(Create(new SurfaceMap([Page], [], false, IsCertain: false)), Ink));
    }

    [Fact]
    public void In_an_opened_area_recognition_sees_everything_but_the_known_field()
    {
        var (text, secret) = (new PixelRect(60, 40, 5, 5), new PixelRect(95, 40, 5, 5));
        var silent = new SurfaceMap([], [Page], true, true) { Fields = [secret.Grow(2)] };
        Assert.True(Has(Show(text, silent.Open(Page)), Ink));
        Assert.False(Has(Show(secret, silent.Open(Page)), Ink));
        Assert.False(Has(Show(text, silent), Ink)); // Not opened.

        static RecognitionPicture Show(PixelRect spot, SurfaceMap map)
        {
            var canvas = new Canvas(Page, Paper);
            canvas.Fill(spot, Ink);
            return RecognitionPicture.Create(canvas.ToImage(), map, [], 10000);
        }
    }

    [Fact]
    public void Leads_back_to_the_screen()
    {
        var picture = RecognitionPicture.Create(new Canvas(Page, Paper).ToImage(), new SurfaceMap([Page], [], false, true), [], 10000);
        Assert.Equal((120, 80), (picture.Width, picture.Height));
        Assert.Equal(new PixelRect(60, 35, 10, 5), picture.ToScreen(new PixelRect(20, 10, 20, 10)));
        Assert.All(picture.Pixels.Chunk(4), pixel => Assert.Equal(255, pixel[3]));
    }

    [Fact]
    public void Stays_within_the_size_recognition_accepts()
    {
        var picture = RecognitionPicture.Create(new Canvas(Page, Paper).ToImage(), new SurfaceMap([Page], [], false, true), [], 30);
        Assert.Equal((30, 20), (picture.Width, picture.Height));
        Assert.Equal(Page, picture.ToScreen(new PixelRect(0, 0, 30, 20)));
    }
}

public class PictureWatchTests
{
    private static readonly PixelRect Page = new(0, 0, 200, 100);
    private static readonly PixelRect Line = new(10, 10, 100, 16);
    private static readonly PixelRect Secret = new(10, 80, 50, 15);
    private static readonly PixelRect Redrawn = new(12, 12, 10, 12);
    private static readonly SurfaceMap Map = new([Page], [Secret], true, true);

    private static ScreenImage Screen(params PixelRect[] dark)
    {
        var canvas = new Canvas(Page, new Rgb(255, 255, 255));
        foreach (var area in dark)
        {
            canvas.Fill(area, new Rgb(0, 0, 0));
        }

        return canvas.ToImage();
    }

    private readonly PictureWatch _watch = new(Screen(Secret), [Line], [Redrawn], Map, [new PixelRect(90, 10, 2, 16)]);

    [Fact]
    public void The_overlay_the_text_cursor_and_password_fields_do_not_count() =>
        Assert.Equal(PictureChange.None, _watch.Compare(Screen(Redrawn, new PixelRect(90, 10, 1, 16)), []));

    [Fact]
    public void Notices_another_letter_in_a_line() =>
        Assert.Equal(PictureChange.AtText, _watch.Compare(Screen(new PixelRect(60, 12, 3, 8)), []));

    [Fact]
    public void Notices_text_elsewhere_once_it_rests()
    {
        Assert.Equal(PictureChange.None, _watch.Compare(Screen(new PixelRect(150, 60, 9, 9)), []));
        Assert.Equal(PictureChange.None, _watch.Compare(Screen(new PixelRect(170, 60, 9, 9)), []));
        Assert.Equal(PictureChange.Elsewhere, _watch.Compare(Screen(new PixelRect(170, 60, 9, 9)), []));
    }

    [Fact]
    public void Another_window_above_is_no_change() => Assert.Equal(
        PictureChange.None, _watch.Compare(Screen(new PixelRect(60, 0, 40, 50)), [new PixelRect(60, 0, 40, 50)]));

    [Fact]
    public void Erases_password_fields_from_every_picture()
    {
        var now = Screen(Page);
        _watch.Compare(now, []);
        var white = new Canvas(Page, new Rgb(255, 255, 255)).ToImage();
        _watch.Compare(white, []);
        Assert.Equal(new Rgb(0, 0, 0), white[20, 85]);
    }
}

public class RegionTests
{
    [Fact]
    public void Can_be_drawn_in_any_direction()
    {
        var expected = new PixelRect(-100, 20, 300, 50);
        Assert.Equal(expected, Regions.ScreenRegion.FromDrag(-100, 20, 200, 70));
        Assert.Equal(expected, Regions.ScreenRegion.FromDrag(200, 70, -100, 20));
        Assert.Equal(expected, Regions.ScreenRegion.FromDrag(200, 20, -100, 70));
    }

    [Fact]
    public void A_click_is_no_choice()
    {
        Assert.Null(Regions.ScreenRegion.FromDrag(5, 5, 5, 5));
        Assert.Null(Regions.ScreenRegion.FromDrag(5, 5, 500, 9));
    }

    [Fact]
    public void Counts_only_for_the_window_it_was_drawn_in()
    {
        var bounds = new PixelRect(0, 0, 100, 50);
        var region = new Regions.WindowRegion(new Regions.WindowId(7, 100), bounds);
        Assert.Equal(bounds, region.For(new Regions.WindowId(7, 100)));
        Assert.Null(region.For(new Regions.WindowId(8, 100))); // Another window of the same program.
        Assert.Null(region.For(new Regions.WindowId(7, 200))); // A new window with the number of the closed one.
        Assert.Null(region.For(null));
    }

    [Theory]
    [InlineData(false, false, Regions.RegionAction.Select)]
    [InlineData(false, true, Regions.RegionAction.Lift)]
    [InlineData(true, false, Regions.RegionAction.Cancel)]
    [InlineData(true, true, Regions.RegionAction.Cancel)]
    public void The_shortcut_selects_cancels_and_lifts(bool isSelecting, bool hasRegion, Regions.RegionAction expected) =>
        Assert.Equal(expected, Regions.RegionDecision.Decide(isSelecting, hasRegion));
}
