using BoldingText.StartTest;

namespace BoldingText.Core.Tests;

public class PictureTests
{
    [Fact]
    public void Difference_is_the_share_of_clearly_changed_pixels()
    {
        var white = Filled(10, 10, 255);
        var changed = Filled(10, 10, 255);
        changed.Pixels[(3 * 10 + 4) * 4] = 0; // One channel is enough.
        changed.Pixels[(7 * 10 + 2) * 4] = 250; // Too small to count.
        changed.Pixels[3] = 0; // Not a colour.

        Assert.Equal(0, white.DifferenceTo(white));
        Assert.Equal(0.01, white.DifferenceTo(changed), 9);
        Assert.Equal(1, white.DifferenceTo(Filled(10, 10, 0)));
    }

    [Fact]
    public void Difference_rejects_other_sizes() =>
        Assert.Throws<ArgumentException>(() => Filled(10, 10, 0).DifferenceTo(Filled(20, 5, 0)));

    [Fact]
    public void Ink_grows_with_dark_pixels()
    {
        Assert.Equal(0, Filled(4, 4, 255).Ink());
        Assert.Equal(1, Filled(4, 4, 0).Ink(), 9);
        Assert.Equal(0.2, Filled(4, 4, 204).Ink(), 9);
    }

    [Fact]
    public void Crop_cuts_out_the_right_pixels()
    {
        var picture = Filled(6, 5, 255);
        picture.Pixels[((2 * 6) + 3) * 4] = 7;

        var part = picture.Crop(3, 2, 2, 3);

        Assert.Equal((2, 3), (part.Width, part.Height));
        Assert.Equal(7, part.Pixels[0]);
        Assert.Equal(1, part.Pixels.Count(value => value == 7));
        Assert.Throws<ArgumentException>(() => picture.Crop(5, 0, 2, 2));
    }

    [Fact]
    public void Areas_on_the_screen_are_found_in_the_picture()
    {
        // The window of the start test: rectangle 30,30 to 930,670, picture without its frame, text next to the frame.
        var picture = Filled(888, 628, 255) with { Left = 39, Top = 32 };
        picture.Pixels[(((81 - 32) * 888) + (100 - 39)) * 4] = 7;

        var text = picture.CropScreen(38, 81, 898, 615);
        Assert.Equal((39, 81, 859, 534), (text.Left, text.Top, text.Width, text.Height));
        Assert.Equal(7, text.Pixels[(100 - 39) * 4]);

        // After moving, the same place in the window gives an equal picture.
        var moved = picture with { Left = 99, Top = 72 };
        Assert.Equal(0, moved.CropScreen(98, 121, 958, 655).DifferenceTo(text));
    }

    [Fact]
    public void Areas_elsewhere_on_the_screen_are_an_error()
    {
        var picture = Filled(100, 50, 255) with { Left = 200, Top = 300 };
        Assert.Equal((100, 50), (picture.CropScreen(196, 296, 304, 354).Width, picture.CropScreen(196, 296, 304, 354).Height));
        Assert.Throws<ArgumentException>(() => picture.CropScreen(190, 300, 250, 340));
        Assert.Throws<ArgumentException>(() => picture.CropScreen(0, 0, 100, 50));
        Assert.Throws<ArgumentException>(() => picture.CropScreen(200, 300, 300, 360));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(24)]
    [InlineData(130)]
    public void Measures_how_far_text_was_scrolled(int distance)
    {
        // Each line has a pattern of its own. A line cut off at the edge has less ink, as without emphasis.
        var after = Text(distance);
        Assert.Equal(distance, after.FindScrolling(Text(0)));
        Assert.Null(Text(1000).FindScrolling(Text(0)));

        static Picture Text(int scrolled)
        {
            var picture = Filled(200, 200, 255);
            for (var i = 0; i < 200 * 200; i++)
            {
                var (x, y) = (i % 200, (i / 200) + scrolled);
                if (y % 20 < 10 && unchecked((uint)((y / 20 * 1000) + (x / 4) + 1) * 2654435761) >> 30 == 0)
                {
                    (picture.Pixels[i * 4], picture.Pixels[(i * 4) + 1], picture.Pixels[(i * 4) + 2]) = (0, 0, 0);
                }
            }

            return picture;
        }
    }

    [Fact]
    public void An_empty_window_is_not_taken_for_the_content()
    {
        ExpectedColor[] expected = [new("text", 0x1A1A1A, 0.01), new("dark paragraph", 0x202830, 0.05)];
        var picture = Filled(20, 10, 255);
        Assert.Equal(
            "text (#1A1A1A fills 0.00 %, needs 1.00 %), dark paragraph (#202830 fills 0.00 %, needs 5.00 %)",
            picture.FindMissing(expected)!.Replace("\u00a0", " ", StringComparison.Ordinal).Replace("00%", "00 %", StringComparison.Ordinal));

        Paint(picture, 0, 4, 0x1A1A1A);
        Assert.StartsWith("dark paragraph (", picture.FindMissing(expected), StringComparison.Ordinal);

        // Slightly different through rounding, and just enough.
        Paint(picture, 20, 10, 0x21272F);
        Assert.Null(picture.FindMissing(expected));

        static void Paint(Picture picture, int first, int count, int color)
        {
            for (var i = first; i < first + count; i++)
            {
                picture.Pixels[i * 4] = (byte)color;
                picture.Pixels[(i * 4) + 1] = (byte)(color >> 8);
                picture.Pixels[(i * 4) + 2] = (byte)(color >> 16);
            }
        }
    }

    [Fact]
    public void Tells_where_pictures_differ()
    {
        var before = Filled(40, 30, 255);
        var after = Filled(40, 30, 255);
        after.Pixels[((15 * 40) + 20) * 4] = 0;
        after.Pixels[((3 * 40) + 38) * 4] = 0;

        Assert.Equal(
            "2 of 1200 pixels differ, from 20,3 to 38,15; 1 in the text area 12,12 to 28,18; 1 within 10 pixels of the edge",
            after.DescribeDifference(before, 12, 12, 28, 18));
        Assert.Equal("no pixel differs", before.DescribeDifference(before, 0, 0, 1, 1));
        Assert.Contains("sizes differ", before.DescribeDifference(Filled(2, 2, 0), 0, 0, 1, 1), StringComparison.Ordinal);
    }

    [Fact]
    public void Main_color_is_the_most_frequent_one()
    {
        var picture = Filled(4, 4, 32);
        picture.Pixels[0] = 200;
        Assert.Equal(0x202020, picture.MainColor());
    }

    private static Picture Filled(int width, int height, byte value)
    {
        var pixels = new byte[width * height * 4];
        Array.Fill(pixels, value);
        return new Picture(width, height, pixels);
    }
}

public class EmphasisMeasureTests
{
    private static Picture Row(string pixels) => new(
        pixels.Length, 1, [.. pixels.SelectMany(pixel => Enumerable.Repeat(pixel switch { '#' => (byte)0, '+' => (byte)128, _ => (byte)255 }, 4))]);

    [Fact]
    public void Tells_emphasised_text_from_the_original_and_from_other_text()
    {
        // Two letters; the emphasis makes each one pixel wider.
        var (without, with) = (Row("#...#..."), Row("##..##.."));
        Assert.Equal(1, with.MeasureEmphasis(with, without));
        Assert.Equal(0, without.MeasureEmphasis(with, without));
        Assert.Equal(0.5, Row("##..#...").MeasureEmphasis(with, without));
        Assert.Null(Row(".#...#..").MeasureEmphasis(with, without)); // Still being scrolled.
        Assert.Null(with.MeasureEmphasis(with, with)); // Nothing to judge by.
    }

    [Fact]
    public void Old_text_is_neither_the_new_one_nor_its_emphasis()
    {
        var (without, with) = (Row("#...#..."), Row("##..##.."));
        Assert.Equal(0, with.MeasureOther(with, without));
        Assert.Equal(0, without.MeasureOther(with, without));

        // One word has its emphasis back already, the other one not yet. That is no old text.
        var half = Row("##..#...");
        Assert.True(half.DifferenceTo(with) > 0 && half.DifferenceTo(without) > 0);
        Assert.Equal(0, half.MeasureOther(with, without));
        Assert.Equal(0.25, Row("#..##..#").MeasureOther(with, without));
    }
}
