using BoldingText.Core.Geometry;
using BoldingText.Core.Text;

namespace BoldingText.Core.Tests;

public class GeometryTests
{
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void Transform_maps_there_and_back(double scale)
    {
        // A monitor to the left of and above the primary one.
        var transform = new OverlayTransform(new PixelRect(-1920, -300, 800, 600), scale);
        var word = new PixelRect(-1870, -200, 90, 30);

        var local = transform.ToOverlay(word);

        Assert.True(local.IsCloseTo(new PixelRect(50 / scale, 100 / scale, 90 / scale, 30 / scale), 1e-9));
        Assert.True(transform.ToScreen(local).IsCloseTo(word, 1e-9));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Transform_rejects_impossible_scales(double scale) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new OverlayTransform(default, scale));

    [Fact]
    public void Intersect_returns_the_common_area()
    {
        var rect = new PixelRect(0, 0, 10, 10);
        Assert.Equal(new PixelRect(5, 6, 5, 4), rect.Intersect(new PixelRect(5, 6, 10, 10)));
        Assert.True(rect.Intersect(new PixelRect(10, 0, 5, 5)).IsEmpty);
        Assert.True(rect.Intersect(default).IsEmpty);
    }

    [Fact]
    public void Rounding_keeps_neighbours_adjacent()
    {
        var left = new PixelRect(-10.6, 0, 20.1, 10).Round();
        var right = new PixelRect(9.5, 0, 7, 10).Round();
        Assert.Equal(left.Right, right.Left);
    }

    [Fact]
    public void Infinite_and_undefined_rectangles_are_empty()
    {
        Assert.True(new PixelRect(double.PositiveInfinity, 0, 1, 1).IsEmpty);
        Assert.True(new PixelRect(0, 0, double.NaN, 1).IsEmpty);
        Assert.True(new PixelRect(0, 0, -1, 1).IsEmpty);
        Assert.False(new PixelRect(-5, -5, 1, 1).IsEmpty);
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("Größe", 5)]
    [InlineData("Größe", 5)]
    [InlineData("a🙂b", 3)]
    [InlineData("👩‍🚀🇪🇺", 2)]
    public void Counts_user_characters(string text, int expected) =>
        Assert.Equal(expected, TextUnits.CountUserCharacters(text));
}
