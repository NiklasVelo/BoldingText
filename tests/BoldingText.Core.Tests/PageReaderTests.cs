using BoldingText.Core.Capture;
using BoldingText.Core.Geometry;

namespace BoldingText.Core.Tests;

public class PageReaderTests
{
    private static ReadBudget Plenty => new(TimeSpan.FromMinutes(1), () => TimeSpan.Zero);

    private static PageContent? Read(FakePage page) => PageReader.Read(page, Plenty);

    [Fact]
    public void Asks_for_the_look_of_a_uniform_page_only_once()
    {
        var page = new FakePage([.. Enumerable.Range(0, 40).Select(i => $"line {i}")]);

        var content = Read(page)!;

        Assert.Equal(40, content.Runs.Count);
        Assert.All(content.Runs, run => Assert.Equal("Font", run.Look!.FontName));
        Assert.Equal(1, page.Calls.Count(call => call.StartsWith("GetLook", StringComparison.Ordinal)));
    }

    [Fact]
    public void Asks_each_line_for_place_and_text_only_once()
    {
        var page = new FakePage([.. Enumerable.Range(0, 40).Select(i => $"line {i}")]);

        Read(page);

        Assert.Equal(40, page.Calls.Count(call => call.StartsWith("GetText", StringComparison.Ordinal)));
        Assert.True(page.Calls.Count <= 90, $"{page.Calls.Count} requests");
    }

    [Fact]
    public void Splits_a_line_with_several_looks()
    {
        var page = new FakePage("plain", "mixed look", "plain") { Mixed = 1 };

        var runs = Read(page)!.Runs;

        Assert.Equal(["plain", "mixed", "look", "plain"], runs.Select(run => run.Text));
        Assert.All(runs, run => Assert.NotNull(run.Look));
    }

    [Fact]
    public void Leaves_out_lines_outside_the_view_without_reading_them()
    {
        var page = new FakePage([.. Enumerable.Range(0, 60).Select(i => $"line {i}")]);

        var content = Read(page)!;

        Assert.True(content.Runs.Count < 60);
        Assert.DoesNotContain("GetText 59", page.Calls);
    }

    [Fact]
    public void Leaves_out_a_line_of_which_only_a_remnant_is_in_view()
    {
        var page = new FakePage("in view", new string('x', 115)) { Remnant = 1 };

        var content = Read(page)!;

        Assert.Equal("in view", Assert.Single(content.Runs).Text);
        Assert.StartsWith("out of view, 115 characters", Assert.Single(content.LeftOut), StringComparison.Ordinal);
    }

    [Fact]
    public void Reports_a_page_without_text()
    {
        Assert.Null(Read(new FakePage()));
        Assert.Null(Read(new FakePage(" ", "\n")));
        Assert.Null(Read(new FakePage("text") { Bounds = default }));
    }

    [Fact]
    public void Gives_up_when_the_time_is_over()
    {
        var now = TimeSpan.Zero;
        var page = new FakePage("a", "b", "c", "d") { AfterCall = () => now += TimeSpan.FromMilliseconds(300) };
        var budget = new ReadBudget(TimeSpan.FromSeconds(1), () => now);

        Assert.Throws<TimeoutException>(() => PageReader.Read(page, budget));
        Assert.True(page.Calls.Count <= 6);
    }

    [Fact]
    public void Can_be_cancelled()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var budget = new ReadBudget(TimeSpan.FromSeconds(1), () => TimeSpan.Zero, source.Token);
        Assert.Throws<OperationCanceledException>(() => PageReader.Read(new FakePage("a"), budget));
    }

    [Fact]
    public void Places_can_be_told_from_the_corner_of_the_window()
    {
        var content = Read(new FakePage("one"))!.Offset(-100, -90);
        Assert.Equal((0, 10), (content.Bounds.Left, content.Bounds.Top));
        Assert.Equal((10, 20), (content.Runs[0].Bounds.Left, content.Runs[0].Bounds.Top));
    }

    [Fact]
    public void Descriptions_do_not_contain_screen_text()
    {
        var content = Read(new FakePage("confidential"))!;
        var chunk = Text.TextChunks.Split("confidential", new Formatting.EmphasisOptions())[0];
        var placed = new Layout.PlacedChunk(
            "confidential", chunk.Words, default, 0, 0, 1, new Layout.TextFont("Font", 1, 400, false), default, default);
        object[] all =
        [
            content, content.Runs[0], chunk, placed, new Tracking.WordDrawing(default, placed, []),
            new Layout.PageScene(default, [placed], new Layout.LayoutReport()), new Layout.LayoutReport(),
        ];
        Assert.All(all, item => Assert.DoesNotContain("confidential", item.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public void Reads_the_lines_again_while_their_places_are_out_of_date()
    {
        var page = new FakePage("one", "two");
        var asked = 0;
        var content = PageReader.Read(page, Plenty, lines =>
        {
            Assert.Equal(["one", "two"], lines.Select(line => line.Text));
            return ++asked < 3;
        });

        Assert.Equal(2, content!.Runs.Count);
        Assert.Equal(3, page.Calls.Count(call => call == "GetVisibleLines"));
        Assert.Single(page.Calls, call => call.StartsWith("GetLook", StringComparison.Ordinal));
    }

    [Fact]
    public void Asks_nothing_more_about_known_lines()
    {
        var page = new FakePage("one", "two", "three");
        var content = PageReader.Read(page, Plenty, isKnown: (text, _) => text != "three");
        Assert.Equal("three", Assert.Single(content!.Runs).Text);
        Assert.Contains("GetLook 2 2", page.Calls);

        // If all are known, there is text nevertheless.
        Assert.Empty(PageReader.Read(new FakePage("one"), Plenty, isKnown: (_, _) => true)!.Runs);
    }

    private sealed class FakePage(params string[] lines) : IPageSource
    {
        private static readonly ReportedLook Look = new("Font", 12, 400, false, false, default);

        public PixelRect Bounds { get; set; } = new(100, 100, 600, 1000);

        public int Mixed { get; init; } = -1;

        /// <summary>The line that comes with a rectangle one pixel wide.</summary>
        public int Remnant { get; init; } = -1;

        public Action? AfterCall { get; init; }

        public List<string> Calls { get; } = [];

        public PixelRect RectangleOf(int line) =>
            new(Bounds.Left + 10, Bounds.Top + 10 + (line * 20), line == Remnant ? 1 : 300, 18);

        public PixelRect GetBounds() => Log("GetBounds", Bounds);

        public IReadOnlyList<IPageLine> GetVisibleLines() =>
            Log("GetVisibleLines", lines.Select((text, i) => new FakeLine(this, i, text)).ToList());

        public ReportedLook? GetLook(IPageLine first, IPageLine last)
        {
            var (from, to) = ((FakeLine)first, (FakeLine)last);
            var mixed = from.Index <= Mixed && to.Index >= Mixed && !from.IsPiece;
            return Log($"GetLook {from.Index} {to.Index}", mixed ? null : Look);
        }

        public IReadOnlyList<IPageLine> SplitByLook(IPageLine line)
        {
            var whole = (FakeLine)line;
            return Log("Split", whole.Text.Split(' ').Select(part => whole with { Text = part, IsPiece = true }).ToList());
        }

        private T Log<T>(string call, T result)
        {
            Calls.Add(call);
            AfterCall?.Invoke();
            return result;
        }

        private sealed record FakeLine(FakePage Page, int Index, string Text, bool IsPiece = false) : IPageLine
        {
            public IReadOnlyList<PixelRect> GetRectangles() => Page.Log("GetRectangles", new[] { Page.RectangleOf(Index) });

            public string GetText() => Page.Log($"GetText {Index}", Text);
        }
    }
}

public class LookResolverTests
{
    [Fact]
    public void Halves_only_where_the_look_differs()
    {
        // One heading, then 63 lines of text.
        var questions = 0;
        var looks = LookResolver.Resolve(64, (first, last) =>
        {
            questions++;
            return first == 0 && last > 0 ? null : first == 0 ? "heading" : "text";
        });

        Assert.Equal("heading", looks[0]);
        Assert.All(looks.Skip(1), look => Assert.Equal("text", look));
        Assert.Equal(13, questions);
    }

    [Fact]
    public void Leaves_mixed_lines_open()
    {
        Assert.Equal(["a", null, "a"], LookResolver.Resolve(3, (first, last) => first <= 1 && last >= 1 ? null : "a"));
        Assert.Empty(LookResolver.Resolve<string>(0, (_, _) => throw new InvalidOperationException()));
    }
}
