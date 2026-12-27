using BoldingText.Core.Formatting;
using BoldingText.Core.Geometry;
using BoldingText.Core.Tracking;

namespace BoldingText.Core.Tests;

public class PlaceCheckTests
{
    private const int LineHeight = 30;
    private static readonly string[] Texts = ["The quick brown fox", "jumps over lazy dogs", "while seven gulls"];

    /// <summary>The first lines as a program tells them.</summary>
    private static List<(string Text, PixelRect Bounds)> Lines(int moved = 0) =>
        [.. Texts.Select((text, i) => (text, new PixelRect(20, 10 + (i * LineHeight) + moved, text.Length * 10, 22)))];

    private static IReadOnlyList<ShownWord> Words(int moved = 0) =>
        [.. WordFollowerTests.ReadPage(exact: true, lines: 3).Select(word => word with { Y = moved })];

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(-60, 0, true)] // Scrolled, but the program does not know it yet.
    [InlineData(-60, -60, false)]
    [InlineData(-3, 0, false)]
    public void Notices_places_that_are_out_of_date(int words, int lines, bool expected) =>
        Assert.Equal(expected, PlaceCheck.IsOutdated(Lines(lines), Words(words)));

    [Fact]
    public void Says_nothing_without_enough_words_from_the_program()
    {
        Assert.False(PlaceCheck.IsOutdated(Lines(200), [.. Words().Take(4)]));
        Assert.False(PlaceCheck.IsOutdated(Lines(200), WordFollowerTests.ReadPage(exact: false, lines: 3)));
        Assert.True(PlaceCheck.IsOutdated([], Words()));
    }

    [Fact]
    public void A_line_is_known_if_all_of_its_words_are_emphasised_there()
    {
        var (words, (text, bounds)) = (Words(), Lines()[1]);
        Assert.Equal(4, Count(text, bounds, words));
        Assert.Equal(0, Count(text, bounds.Offset(0, LineHeight), words));
        Assert.Equal(0, Count(text + " again", bounds, words));
        Assert.Equal(0, Count("jumps over over dogs", bounds, words));
        Assert.Equal(0, Count(text, bounds, [.. words.SkipLast(4)]));
        Assert.Equal(0, Count("...", bounds, words));

        static int Count(string text, PixelRect bounds, IReadOnlyList<ShownWord> words) =>
            PlaceCheck.CountKnown(text, bounds, words, EmphasisOptions.Default);
    }
}
