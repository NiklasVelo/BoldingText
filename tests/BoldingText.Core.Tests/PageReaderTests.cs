using BoldingText.Core.Capture;
using BoldingText.Core.Geometry;
using BoldingText.Core.Tracking;

namespace BoldingText.Core.Tests;

public class PageReaderTests
{
    private static ReadBudget Plenty => new(TimeSpan.FromMinutes(1), () => TimeSpan.Zero);

    private static PageResult Read(FakePage page, bool withLooks = true) => PageReader.Read(page, withLooks, Plenty);

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public void Asks_a_possible_password_element_for_nothing_else(bool? isPassword)
    {
        var page = new FakePage("secret") { Password = isPassword };

        Assert.Equal(CaptureStatus.Refused, Read(page).Status);
        Assert.Null(PageReader.ReadMarks(page));
        Assert.Equal(["IsPassword", "IsPassword"], page.Calls);
    }

    [Fact]
    public void Reads_nothing_if_the_fields_of_the_page_are_unknown()
    {
        var page = new FakePage("text") { Fields = null };

        Assert.Equal(CaptureStatus.Refused, Read(page).Status);
        Assert.DoesNotContain(page.Calls, call => call.StartsWith("GetText", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public void Never_reads_a_line_with_a_password_field_on_it(bool? isPassword)
    {
        var page = new FakePage("Name", "Password secret", "Other");
        page.Fields = [new FakeField(isPassword, page.RectangleOf(1), Contains: false)];

        var content = Read(page).Content!;

        Assert.Equal(["Name", "Other"], content.Runs.Select(run => run.Text));
        Assert.Equal(["Name", "Other"], content.State.Lines.Select(line => line.Text));
        Assert.Equal([page.RectangleOf(1)], content.ProtectedAreas);
        Assert.DoesNotContain("GetText 1", page.Calls);
        Assert.Contains("GetText 0", page.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public void Never_reads_a_line_whose_text_belongs_to_a_password_field_elsewhere(bool? contains)
    {
        // The field reports no place, but its text is (or could be) part of the line.
        var page = new FakePage("secret") { Fields = [new FakeField(true, default, contains)] };

        Assert.Equal(CaptureStatus.Empty, Read(page).Status);
        Assert.DoesNotContain("GetText 0", page.Calls);
    }

    [Fact]
    public void Reads_lines_with_other_fields()
    {
        var page = new FakePage("Name Jane");
        page.Fields = [new FakeField(false, page.RectangleOf(0), Contains: true)];

        Assert.Single(Read(page).Content!.Runs);
    }

    [Fact]
    public void Asks_for_the_look_of_a_uniform_page_only_once()
    {
        var page = new FakePage([.. Enumerable.Range(0, 40).Select(i => $"line {i}")]);

        var content = Read(page).Content!;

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

        var runs = Read(page).Content!.Runs;

        Assert.Equal(["plain", "mixed", "look", "plain"], runs.Select(run => run.Text));
        Assert.All(runs, run => Assert.NotNull(run.Look));
    }

    [Fact]
    public void Does_not_ask_for_looks_when_only_comparing()
    {
        var page = new FakePage("text");
        var content = Read(page, withLooks: false).Content!;

        Assert.Empty(content.Runs);
        Assert.DoesNotContain(page.Calls, call => call.StartsWith("GetLook", StringComparison.Ordinal));
        Assert.Equal(TargetChange.None, Read(page).Content!.State.CompareTo(content.State));
    }

    [Fact]
    public void Leaves_out_lines_outside_the_view_without_reading_them()
    {
        var page = new FakePage([.. Enumerable.Range(0, 60).Select(i => $"line {i}")]);

        var content = Read(page).Content!;

        Assert.True(content.Runs.Count < 60);
        Assert.DoesNotContain("GetText 59", page.Calls);
    }

    [Fact]
    public void Leaves_out_a_line_of_which_only_a_remnant_is_in_view()
    {
        var page = new FakePage("in view", new string('x', 115)) { Remnant = 1 };

        var content = Read(page).Content!;

        Assert.Equal("in view", Assert.Single(content.Runs).Text);
        Assert.Single(content.State.Lines);
        Assert.StartsWith("out of view, 115 characters", Assert.Single(content.LeftOut!), StringComparison.Ordinal);
    }

    [Fact]
    public void Reports_a_page_without_text()
    {
        Assert.Equal(CaptureStatus.Empty, Read(new FakePage()).Status);
        Assert.Equal(CaptureStatus.Empty, Read(new FakePage(" ", "\n")).Status);
        Assert.Equal(CaptureStatus.Empty, Read(new FakePage("text") { Bounds = default }).Status);
    }

    [Fact]
    public void Gives_up_when_the_time_is_over()
    {
        var now = TimeSpan.Zero;
        var page = new FakePage("a", "b", "c", "d") { AfterCall = () => now += TimeSpan.FromMilliseconds(300) };
        var budget = new ReadBudget(TimeSpan.FromSeconds(1), () => now);

        Assert.Throws<TimeoutException>(() => PageReader.Read(page, true, budget));
        Assert.True(page.Calls.Count <= 6);
    }

    [Fact]
    public void Can_be_cancelled()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var budget = new ReadBudget(TimeSpan.FromSeconds(1), () => TimeSpan.Zero, source.Token);
        Assert.Throws<OperationCanceledException>(() => PageReader.Read(new FakePage("a"), true, budget));
    }

    [Fact]
    public void Notices_moving_scrolling_and_editing()
    {
        var page = new FakePage("one", "two");
        var before = Read(page).Content!;

        page.Bounds = page.Bounds.Offset(40, -10);
        Assert.Equal(TargetChange.Moved, before.State.CompareTo(Read(page).Content!.State));
        Assert.Equal(TargetChange.Moved, before.Marks.CompareTo(PageReader.ReadMarks(page)!));

        page.Scrolled = 5;
        Assert.Equal(TargetChange.Invalidated, before.State.CompareTo(Read(page).Content!.State));
        Assert.Equal(TargetChange.Invalidated, before.Marks.CompareTo(PageReader.ReadMarks(page)!));

        var edited = Read(new FakePage("one", "twp")).Content!;
        Assert.Equal(TargetChange.Invalidated, before.State.CompareTo(edited.State));
        Assert.Equal(TargetChange.Invalidated, before.State.CompareTo(Read(new FakePage("one")).Content!.State));
    }

    [Fact]
    public void Looks_again_only_at_the_lines_it_has_read()
    {
        var page = new FakePage("one", "Password secret", "three");
        page.Fields = [new FakeField(true, page.RectangleOf(1), Contains: false)];
        var content = Read(page).Content!;
        page.Calls.Clear();

        Assert.Equal(TargetChange.None, PageReader.CheckLines(page, content, Plenty));
        Assert.Equal(["IsPassword", "GetBounds", "ReadAgain 0", "ReadAgain 2"], page.Calls);

        page.Bounds = page.Bounds.Offset(30, 5);
        Assert.Equal(TargetChange.Moved, PageReader.CheckLines(page, content, Plenty));

        page.Edited = 2;
        Assert.Equal(TargetChange.Invalidated, PageReader.CheckLines(page, content, Plenty));
    }

    [Fact]
    public void Looking_again_stops_at_a_password_and_can_be_impossible()
    {
        var page = new FakePage("one");
        var content = Read(page).Content!;
        page.Password = null;
        page.Calls.Clear();
        Assert.Equal(TargetChange.Invalidated, PageReader.CheckLines(page, content, Plenty));
        Assert.Equal(["IsPassword"], page.Calls);

        var simple = new FakePage("one") { CanReadAgain = false };
        Assert.Null(PageReader.CheckLines(simple, Read(simple).Content!, Plenty));
    }

    [Fact]
    public void Descriptions_do_not_contain_screen_text()
    {
        var result = Read(new FakePage("confidential"));
        var content = result.Content!;
        var chunk = Text.TextChunks.Split("confidential", new Formatting.EmphasisOptions())[0];
        var placed = new Layout.PlacedChunk(
            "confidential", chunk.Words, default, 0, 0, 1, new Layout.TextFont("Font", 1, 400, false), default, default);
        object[] all =
        [
            result, content, content.State, content.State.Lines[0], content.Runs[0], content.Marks, chunk, placed,
            new Layout.PageScene(default, [placed], new Layout.LayoutReport()), new Layout.LayoutReport(),
        ];
        Assert.All(all, item => Assert.DoesNotContain("confidential", item.ToString(), StringComparison.Ordinal));
    }

    private sealed record FakeField(bool? IsPassword, PixelRect Bounds, bool? Contains) : IPageField
    {
        public bool? Touches(IPageLine line) => Contains;
    }

    private sealed class FakePage(params string[] lines) : IPageSource
    {
        private static readonly ReportedLook Look = new("Font", 12, 400, false, false, default);

        public bool? Password { get; set; } = false;

        public PixelRect Bounds { get; set; } = new(100, 100, 600, 1000);

        public IReadOnlyList<IPageField>? Fields { get; set; } = [];

        public double Scrolled { get; set; }

        public int Mixed { get; init; } = -1;

        /// <summary>The line that comes with a rectangle one pixel wide.</summary>
        public int Remnant { get; init; } = -1;

        public bool CanReadAgain { get; init; } = true;

        public int Edited { get; set; } = -1;

        public Action? AfterCall { get; init; }

        public List<string> Calls { get; } = [];

        public bool? IsPassword => Log("IsPassword", Password);

        public PixelRect RectangleOf(int line) =>
            new(Bounds.Left + 10, Bounds.Top + 10 - Scrolled + (line * 20), line == Remnant ? 1 : 300, 18);

        public PixelRect GetBounds() => Log("GetBounds", Bounds);

        public IReadOnlyList<IPageField>? GetFields() => Log("GetFields", Fields);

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

        public IReadOnlyList<PixelRect> GetMarks() =>
            Log<IReadOnlyList<PixelRect>>("GetMarks", lines.Length == 0 ? [] : [RectangleOf(0), RectangleOf(lines.Length - 1)]);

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

            public PageLineState? ReadAgain() => Page.CanReadAgain
                ? Page.Log($"ReadAgain {Index}", new PageLineState(Page.Edited == Index ? "changed" : Text, Page.RectangleOf(Index)))
                : null;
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
