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
    public void Text_right_at_the_edge_of_a_window_can_be_cut_out()
    {
        // As in Notepad: the text area begins one pixel to the left of the picture, which leaves out the frame.
        var picture = Filled(882, 630, 255) with { Left = 99, Top = 72 };
        picture.Pixels[((50 * 882) + 3) * 4] = 7;

        var quarter = picture.CropWindow(-1, 49, 430, 300);
        Assert.Equal((99, 121, 430, 251), (quarter.Left, quarter.Top, quarter.Width, quarter.Height));
        Assert.Equal(7, quarter.Pixels[(430 + 3) * 4]);
        Assert.Equal(0, (picture with { Left = 39, Top = 32 }).CropWindow(-1, 49, 430, 300).DifferenceTo(quarter));
        Assert.Throws<ArgumentException>(() => picture.CropWindow(-5, 49, 430, 300));
        Assert.Contains("-1,49 with 431 x 251", Assert.Throws<ArgumentException>(() => picture.Crop(-1, 49, 431, 251)).Message, StringComparison.Ordinal);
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
