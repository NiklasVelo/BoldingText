using BoldingText.Core.Capture;
using BoldingText.Core.Geometry;
using BoldingText.Core.Layout;

namespace BoldingText.Core.Tests;

public class OverlayLayoutTests
{
    private static readonly PixelRect Bounds = new(200, 100, 600, 400);

    private static OverlayScene Arrange(
        PixelRect word, double targetScale = 1, double overlayScale = 1, PixelRect? bounds = null, string text = "word")
    {
        var state = new TargetState(bounds ?? Bounds, new VisibleText(text, word));
        return OverlayLayout.Arrange(
            new TextSnapshot(state, [new CapturedWord(text, 2, word)]), 20, targetScale, overlayScale, new FakeMeasurer());
    }

    [Fact]
    public void Narrows_a_word_to_its_original_width()
    {
        // Natural width: two emphasised letters of 12 and two normal ones of 10.
        var placed = Assert.Single(Arrange(new PixelRect(250, 130, 40, 24)).Words);

        Assert.Equal(40, 44 * placed.HorizontalScale, 9);
        Assert.Equal(new PixelRect(50, 30, 40, 24), placed.Mask);
        Assert.Equal(50, placed.Left);
        Assert.Equal(30, placed.Top);
    }

    [Fact]
    public void Never_stretches_a_word() =>
        Assert.Equal(1, Assert.Single(Arrange(new PixelRect(250, 130, 80, 24)).Words).HorizontalScale);

    [Fact]
    public void Keeps_the_original_if_the_word_would_become_too_narrow() =>
        Assert.Empty(Arrange(new PixelRect(250, 130, 20, 24)).Words);

    [Fact]
    public void Shortens_the_emphasis_if_that_makes_the_word_fit()
    {
        // Plain letters take 10, emphasised ones 12; 31 is enough for 43 but not for 44 units at 70 percent and more.
        var bounds = new PixelRect(250, 130, 30.2, 24);
        Assert.Equal(1, Assert.Single(Arrange(bounds).Words).EmphasisLength);
    }

    [Fact]
    public void Centres_the_text_in_a_higher_line() =>
        Assert.Equal(35, Assert.Single(Arrange(new PixelRect(250, 130, 44, 34)).Words).Top);

    [Fact]
    public void Keeps_the_original_of_a_line_cut_off_at_the_edge() =>
        Assert.Empty(Arrange(new PixelRect(250, 100, 44, 12)).Words);

    [Theory]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    public void Scaled_monitors_give_the_same_layout(double scale)
    {
        var plain = Arrange(new PixelRect(240, 140, 44, 24), bounds: new PixelRect(200, 100, 600, 400));
        var scaled = Arrange(
            new PixelRect(240 * scale, 140 * scale, 44 * scale, 24 * scale),
            scale,
            scale,
            new PixelRect(200 * scale, 100 * scale, 600 * scale, 400 * scale));

        Assert.Equal(plain.FontSize, scaled.FontSize);
        Assert.Equal(plain.Words[0].Left, scaled.Words[0].Left, 9);
        Assert.Equal(plain.Words[0].Top, scaled.Words[0].Top, 9);
        Assert.Equal(1, scaled.Words[0].HorizontalScale, 9);
    }

    [Fact]
    public void Text_keeps_its_size_in_pixels_while_the_scales_differ()
    {
        // The target already uses 200 percent, the overlay still 100.
        var scene = Arrange(new PixelRect(250, 130, 88, 48), targetScale: 2, overlayScale: 1);

        Assert.Equal(40, scene.FontSize);
        Assert.Equal(1, Assert.Single(scene.Words).HorizontalScale);
    }

    [Fact]
    public void Mask_stays_inside_the_element()
    {
        var placed = Assert.Single(Arrange(new PixelRect(780, 130, 44, 24)).Words);
        Assert.Equal(new PixelRect(580, 30, 20, 24), placed.Mask);
    }

    [Fact]
    public void Masks_and_overlay_lie_on_whole_pixels()
    {
        var scene = Arrange(new PixelRect(250.4, 130.6, 44.3, 24.2), bounds: new PixelRect(199.7, 100.2, 600.4, 400));
        Assert.Equal(new PixelRect(200, 100, 600, 400), scene.ScreenBounds);
        Assert.Equal(new PixelRect(50, 31, 45, 24), Assert.Single(scene.Words).Mask);
    }

    private sealed class FakeMeasurer : ITextMeasurer
    {
        public double MeasureWidth(string word, int emphasisLength, double fontSize) =>
            fontSize * ((emphasisLength * 0.6) + ((word.Length - emphasisLength) * 0.5));

        public double MeasureLineHeight(double fontSize) => fontSize * 1.2;
    }
}
