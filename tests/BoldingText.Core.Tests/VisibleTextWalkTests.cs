using BoldingText.Core.Capture;
using BoldingText.Core.Geometry;

namespace BoldingText.Core.Tests;

public class VisibleTextWalkTests
{
    private static readonly PixelRect View = new(0, 1000, 800, 600);
    private int _requests;

    private VisibleTextResult<Item> Collect(params Item[] children) => VisibleTextWalk.Collect(
        new Item("root", PageNodeKind.Container, default, children),
        View,
        item =>
        {
            _requests++;
            return item.Children;
        },
        item => new PageNode(item.Kind, item.IsPassword, item.IsOffscreen, item.Bounds),
        () => { });

    private static Item Text(string name, double top) => new(name, PageNodeKind.Text, new PixelRect(10, top, 700, 60), []);

    private static Item Group(string name, double top, params Item[] children) =>
        new(name, PageNodeKind.Container, new PixelRect(10, top, 700, 60), children);

    private static string[] Names(IEnumerable<Item> items) => [.. items.Select(item => item.Name)];

    [Fact]
    public void Effort_depends_on_the_view_and_not_on_the_length_of_the_page()
    {
        var page = Enumerable.Range(0, 5000).Select(i => Group($"p{i}", i * 100, Text($"t{i}", i * 100))).ToArray();

        var found = Collect(page);

        // The paragraphs at 1000 to 1500; one request for the page, and two for each of them.
        Assert.Equal(["t10", "t11", "t12", "t13", "t14", "t15"], Names(found.Texts));
        Assert.Equal(13, _requests);
    }

    [Fact]
    public void Keeps_the_order_of_the_page() => Assert.Equal(
        ["a", "b", "c", "d"],
        Names(Collect(
            Text("a", 1000),
            Group("g", 1100, Text("b", 1100), Group("link", 1100, Text("c", 1100))),
            Text("d", 1200)).Texts));

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public void Never_opens_or_returns_what_could_be_a_password(bool? isPassword)
    {
        var found = Collect(
            Text("label", 1000),
            new Item("secret", PageNodeKind.Field, new PixelRect(10, 1100, 200, 30), [Text("inside", 1100)]) { IsPassword = isPassword },
            Text("odd", 1200) with { IsPassword = isPassword });

        Assert.Equal(["label"], Names(found.Texts));
        Assert.Equal(["odd", "secret"], Names(found.Fields).Order());
        Assert.Equal(2, _requests);
    }

    [Fact]
    public void Takes_other_fields_as_one_text()
    {
        var found = Collect(new Item("name", PageNodeKind.Field, new PixelRect(10, 1100, 200, 30), [Text("inside", 1100)]));

        Assert.Equal(["name"], Names(found.Texts));
        Assert.Equal(["name"], Names(found.Fields));
        Assert.Equal(1, _requests);
    }

    [Fact]
    public void Leaves_out_what_is_hidden_but_not_what_has_no_place()
    {
        // Containers without a place of their own can have visible content.
        var found = Collect(
            Text("hidden", 1000) with { IsOffscreen = true },
            Text("above", 900),
            new Item("no place", PageNodeKind.Container, default, [Text("inside", 1000)]),
            Group("empty", 1000),
            new Item("not only text", PageNodeKind.Text, new PixelRect(10, 1100, 700, 60), [Text("part", 1100)]));

        Assert.Equal(["inside", "part"], Names(found.Texts));
    }

    [Fact]
    public void Ends_when_the_time_is_over() => Assert.Throws<TimeoutException>(() => VisibleTextWalk.Collect(
        1, View, item => [item + 1], _ => new PageNode(PageNodeKind.Container, false, false, View), new Limit(50).Check));

    private sealed class Limit(int count)
    {
        private int _left = count;

        public void Check()
        {
            if (--_left < 0)
            {
                throw new TimeoutException();
            }
        }
    }

    private sealed record Item(string Name, PageNodeKind Kind, PixelRect Bounds, Item[] Children)
    {
        public bool? IsPassword { get; init; } = false;

        public bool IsOffscreen { get; init; }
    }
}
