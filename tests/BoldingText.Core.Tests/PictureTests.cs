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
