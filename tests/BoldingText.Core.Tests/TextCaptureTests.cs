using BoldingText.Core.Capture;
using BoldingText.Core.Formatting;
using BoldingText.Core.Geometry;

namespace BoldingText.Core.Tests;

public class TextCaptureTests
{
    private const double CharacterWidth = 10;
    private const double LineHeight = 20;

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public void Never_asks_a_possible_password_field_for_text(bool? isPassword)
    {
        var target = new FakeTarget("secret") { Password = isPassword };

        Assert.False(TextCapture.MayRead(target));
        Assert.Null(TextCapture.ReadState(target));
        var result = TextCapture.Capture(target, EmphasisOptions.Default);

        Assert.Equal(CaptureStatus.Refused, result.Status);
        Assert.Null(result.Snapshot);
        Assert.Equal(0, target.Reads);
    }

    [Fact]
    public void Asks_for_the_password_property_before_the_text()
    {
        var target = new FakeTarget("word");
        TextCapture.Capture(target, EmphasisOptions.Default);
        Assert.Equal("IsPassword", target.Calls[0]);
    }

    [Fact]
    public void Drops_everything_if_the_element_becomes_a_password_field_meanwhile()
    {
        var target = new FakeTarget("word");
        target.AfterLines = () => target.Password = true;

        var result = TextCapture.Capture(target, EmphasisOptions.Default);

        Assert.Equal(CaptureStatus.Refused, result.Status);
        Assert.Null(result.Snapshot);
    }

    [Fact]
    public void Captures_words_with_their_place()
    {
        var result = TextCapture.Capture(new FakeTarget("Jörg gießt", "7 Beete"), EmphasisOptions.Default);

        Assert.Equal(CaptureStatus.Success, result.Status);
        Assert.Equal(
            [
                new CapturedWord("Jörg", 2, new PixelRect(100, 100, 40, 20)),
                new CapturedWord("gießt", 2, new PixelRect(150, 100, 50, 20)),
                new CapturedWord("Beete", 2, new PixelRect(120, 120, 50, 20)),
            ],
            result.Snapshot!.Words);
    }

    [Fact]
    public void Leaves_out_words_that_cannot_be_located_in_one_piece()
    {
        var target = new FakeTarget("one two three four");
        target.Locator = (word, rect) => word switch
        {
            "one" => [],
            "two" => [rect, rect.Offset(0, 20)],
            "three" => [default],
            _ => [rect],
        };

        var result = TextCapture.Capture(target, EmphasisOptions.Default);

        Assert.Equal("four", Assert.Single(result.Snapshot!.Words).Text);
    }

    [Fact]
    public void Leaves_out_words_outside_the_element()
    {
        var target = new FakeTarget("inside outside")
        {
            Locator = (word, rect) => [word == "outside" ? rect.Offset(5000, 0) : rect],
        };

        Assert.Single(TextCapture.Capture(target, EmphasisOptions.Default).Snapshot!.Words);
    }

    [Fact]
    public void Reports_a_change_during_the_capture()
    {
        var target = new FakeTarget("word");
        target.AfterLines = () => target.Bounds = target.Bounds.Offset(3, 0);

        Assert.Equal(CaptureStatus.Unstable, TextCapture.Capture(target, EmphasisOptions.Default).Status);
    }

    [Fact]
    public void Reports_an_element_without_visible_text()
    {
        Assert.Equal(CaptureStatus.Empty, TextCapture.Capture(new FakeTarget(), EmphasisOptions.Default).Status);
        Assert.Equal(
            CaptureStatus.Empty,
            TextCapture.Capture(new FakeTarget("word") { Bounds = default }, EmphasisOptions.Default).Status);
    }

    [Fact]
    public void Can_be_cancelled()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.Throws<OperationCanceledException>(
            () => TextCapture.Capture(new FakeTarget("word"), EmphasisOptions.Default, source.Token));
    }

    [Fact]
    public void Descriptions_do_not_contain_screen_text()
    {
        var result = TextCapture.Capture(new FakeTarget("confidential"), EmphasisOptions.Default);
        var placed = new Layout.PlacedWord("confidential", 3, default, 0, 0, 1);
        object[] all =
        [
            result, result.Snapshot!, result.Snapshot!.State, result.Snapshot.State.Visible!, result.Snapshot.Words[0],
            placed, new Layout.OverlayScene(default, 12, [placed]),
        ];
        Assert.All(all, item => Assert.DoesNotContain("confidential", item.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public void Core_does_not_use_network_libraries()
    {
        var references = typeof(TextCapture).Assembly.GetReferencedAssemblies().Select(name => name.Name!);
        Assert.DoesNotContain(references, name => name.StartsWith("System.Net", StringComparison.Ordinal));
    }

    private sealed class FakeTarget(params string[] lines) : ITextTarget
    {
        public bool? Password { get; set; } = false;

        public PixelRect Bounds { get; set; } = new(100, 100, 400, 300);

        public Func<string, PixelRect, IReadOnlyList<PixelRect>> Locator { get; set; } = (_, rect) => [rect];

        public Action? AfterLines { get; set; }

        public List<string> Calls { get; } = [];

        public int Reads => Calls.Count(call => call != "IsPassword");

        public bool? IsPassword
        {
            get
            {
                Calls.Add("IsPassword");
                return Password;
            }
        }

        public PixelRect GetBounds()
        {
            Calls.Add("GetBounds");
            return Bounds;
        }

        public VisibleText? GetVisibleText()
        {
            Calls.Add("GetVisibleText");
            return lines.Length == 0
                ? null
                : new VisibleText(string.Join('\n', lines), new PixelRect(Bounds.Left, Bounds.Top, 50, LineHeight));
        }

        public IEnumerable<ITextLine> GetVisibleLines()
        {
            Calls.Add("GetVisibleLines");
            for (var i = 0; i < lines.Length; i++)
            {
                yield return new FakeLine(this, lines[i], Bounds.Top + (i * LineHeight));
            }

            AfterLines?.Invoke();
        }

        private sealed class FakeLine(FakeTarget target, string text, double top) : ITextLine
        {
            public string Text => text;

            public IReadOnlyList<PixelRect> Locate(int start, int length) => target.Locator(
                text.Substring(start, length),
                new PixelRect(
                    target.Bounds.Left + (start * CharacterWidth), top, length * CharacterWidth, LineHeight));
        }
    }
}
