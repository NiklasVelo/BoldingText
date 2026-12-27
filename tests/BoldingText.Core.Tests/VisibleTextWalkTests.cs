using BoldingText.Core.Capture;
using BoldingText.Core.Geometry;

namespace BoldingText.Core.Tests;

public class VisibleTextWalkTests
{
    private static readonly PixelRect View = new(0, 1000, 800, 600);
    private int _requests;

    private IReadOnlyList<Item> Collect(params Item[] children) => VisibleTextWalk.Collect(
        new Item("root", PageNodeKind.Container, default, children),
        View,
        item =>
        {
            _requests++;
            return item.Children;
        },
        item => new PageNode(item.Kind, item.IsOffscreen, item.Bounds),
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

        // The paragraphs at 1000 to 1500 and three on each side; one request for the page, and two for each of them.
        Assert.Equal(Enumerable.Range(7, 12).Select(i => $"t{i}"), Names(found));
        Assert.Equal(25, _requests);
    }

    [Fact]
    public void Keeps_the_order_of_the_page() => Assert.Equal(
        ["a", "b", "c", "d"],
        Names(Collect(
            Text("a", 1000),
            Group("g", 1100, Text("b", 1100), Group("link", 1100, Text("c", 1100))),
            Text("d", 1200))));

    [Fact]
    public void Takes_an_input_field_as_one_text()
    {
        var found = Collect(new Item("name", PageNodeKind.Field, new PixelRect(10, 1100, 200, 30), [Text("inside", 1100)]));

        Assert.Equal(["name"], Names(found));
        Assert.Equal(1, _requests);
    }

    [Fact]
    public void Leaves_out_what_is_hidden_but_not_what_has_no_place()
    {
        // Containers without a place of their own can have visible content.
        var found = Collect(
            Text("hidden", 1000) with { IsOffscreen = true },
            Text("far above", 600),
            Text("far below", 1950),
            new Item("no place", PageNodeKind.Container, default, [Text("inside", 1000)]),
            Group("empty", 1000),
            new Item("not only text", PageNodeKind.Text, new PixelRect(10, 1100, 700, 60), [Text("part", 1100)]));

        Assert.Equal(["inside", "part"], Names(found));
    }

    [Fact]
    public void Finds_what_has_just_been_scrolled_into_view_although_its_old_place_is_told() => Assert.Equal(
        ["last line", "new"],
        Names(Collect(
            Text("last line", 1500),
            Group("paragraph", 1650, Text("new", 1650) with { IsOffscreen = true }) with { IsOffscreen = true })));

    [Fact]
    public void Ends_when_the_time_is_over() => Assert.Throws<TimeoutException>(() => VisibleTextWalk.Collect(
        1, View, item => [item + 1], _ => new PageNode(PageNodeKind.Container, false, View), new Limit(50).Check));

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
        public bool IsOffscreen { get; init; }
    }
}
