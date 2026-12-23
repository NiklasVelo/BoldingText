namespace BoldingText.StartTest;

/// <summary>Pixels of a part of the screen: four bytes each (blue, green, red, unused), row by row.</summary>
internal sealed record Picture(int Width, int Height, byte[] Pixels)
{
    /// <summary>
    /// More pixels than this, as a share, that belong neither to the new text nor to its emphasis are old text. That is less
    /// than one line of text in a window of the start test.
    /// </summary>
    public const double OldText = 0.001;

    public const string Unknown = "unknown";

    /// <summary>Smaller differences in a colour channel do not count, such as rounding while drawing.</summary>
    private const int Tolerance = 40;

    /// <summary>Place of the first column on the screen.</summary>
    public int Left { get; init; }

    /// <summary>Place of the first row on the screen.</summary>
    public int Top { get; init; }

    /// <summary>When and under which circumstances it was taken, for finding problems.</summary>
    public string Circumstances { get; init; } = Unknown;

    /// <summary>
    /// Names the expected colours that are missing. A window can be open long before its content is drawn, and an empty
    /// one is as steady as a finished one.
    /// </summary>
    /// <returns>Null if everything is there.</returns>
    public string? FindMissing(IReadOnlyList<ExpectedColor> expected)
    {
        var missing = expected
            .Select(color => (Color: color, Share: ShareOf(color.Value)))
            .Where(entry => entry.Share < entry.Color.MinimumShare)
            .Select(entry => FormattableString.Invariant(
                $"{entry.Color.What} (#{entry.Color.Value:X6} fills {entry.Share:P2}, needs {entry.Color.MinimumShare:P2})"))
            .ToList();
        return missing.Count == 0 ? null : string.Join(", ", missing);
    }

    /// <summary>
    /// Cuts out an area given by its place on the screen when the picture was taken. The outermost pixels of a window
    /// belong to its frame and are not in the picture, so the area may reach out of it a little.
    /// </summary>
    public Picture CropScreen(int left, int top, int right, int bottom)
    {
        const int frame = 4;
        if (left < Left - frame || top < Top - frame || right > Left + Width + frame || bottom > Top + Height + frame)
        {
            throw new ArgumentException(
                $"The area {left},{top} to {right},{bottom} is not inside the picture {Left},{Top} to {Left + Width},{Top + Height}.");
        }

        var (x, y) = (Math.Max(left, Left), Math.Max(top, Top));
        return Crop(x - Left, y - Top, Math.Min(right, Left + Width) - x, Math.Min(bottom, Top + Height) - y);
    }

    public Picture Crop(int left, int top, int width, int height)
    {
        if (left < 0 || top < 0 || width <= 0 || height <= 0 || left + width > Width || top + height > Height)
        {
            throw new ArgumentException(
                $"The area {left},{top} with {width} x {height} pixels is not inside the picture with {Width} x {Height}.");
        }

        var pixels = new byte[width * height * 4];
        for (var row = 0; row < height; row++)
        {
            Array.Copy(Pixels, (((top + row) * Width) + left) * 4, pixels, row * width * 4, width * 4);
        }

        return new Picture(width, height, pixels)
        {
            Left = Left + left,
            Top = Top + top,
            Circumstances = Circumstances,
        };
    }

    /// <summary>Share of pixels that clearly differ, from 0 to 1.</summary>
    public double DifferenceTo(Picture other)
    {
        if (Width != other.Width || Height != other.Height)
        {
            throw new ArgumentException("The pictures differ in size.", nameof(other));
        }

        var different = 0;
        for (var i = 0; i < Pixels.Length; i += 4)
        {
            different += DiffersAt(other, i) ? 1 : 0;
        }

        return (double)different / (Width * Height);
    }

    /// <summary>Average darkness, from 0 (white) to 1 (black). On a white background, bolder text gives more.</summary>
    public double Ink()
    {
        long sum = 0;
        for (var i = 0; i < Pixels.Length; i += 4)
        {
            sum += (3 * 255) - Pixels[i] - Pixels[i + 1] - Pixels[i + 2];
        }

        return sum / (3.0 * 255 * Width * Height);
    }

    /// <summary>Share of pixels with almost exactly this colour (0xRRGGBB), from 0 to 1.</summary>
    private double ShareOf(int color)
    {
        const int rounding = 6;
        var count = 0;
        for (var i = 0; i < Pixels.Length; i += 4)
        {
            count += Math.Abs(Pixels[i] - (color & 0xFF)) <= rounding
                && Math.Abs(Pixels[i + 1] - ((color >> 8) & 0xFF)) <= rounding
                && Math.Abs(Pixels[i + 2] - ((color >> 16) & 0xFF)) <= rounding ? 1 : 0;
        }

        return (double)count / (Width * Height);
    }

    /// <summary>
    /// Compares a picture of a film with two others of the same place: the emphasised text and the original.
    /// </summary>
    /// <returns>
    /// From 0 (looks like the original) to 1 (emphasised as expected), or null if the picture shows something else, such as
    /// the text on its way while it is being scrolled.
    /// </returns>
    public double? MeasureEmphasis(Picture with, Picture without)
    {
        const double sameText = 0.99;
        var (emphasis, emphasized, rest, same) = (0, 0, 0, 0);
        for (var i = 0; i < Pixels.Length; i += 4)
        {
            if (with.DiffersAt(without, i))
            {
                emphasis++;
                emphasized += DiffersAt(with, i) ? 0 : 1;
            }
            else
            {
                rest++;
                same += DiffersAt(with, i) ? 0 : 1;
            }
        }

        return emphasis == 0 || same < rest * sameText ? null : (double)emphasized / emphasis;
    }

    /// <summary>
    /// Share of pixels that look neither like the emphasised text nor like the original. Words can have their emphasis or not,
    /// each for itself; whatever is left is old text or emphasis in a wrong place.
    /// </summary>
    public double MeasureOther(Picture with, Picture without)
    {
        var other = 0;
        for (var i = 0; i < Pixels.Length; i += 4)
        {
            other += DiffersAt(with, i) && DiffersAt(without, i) ? 1 : 0;
        }

        return (double)other / (Width * Height);
    }

    /// <summary>
    /// How many rows the text has moved up since an earlier picture of the same place. Whatever is further down than that
    /// has come into view only now.
    /// </summary>
    /// <returns>Null if nothing of the earlier picture is left.</returns>
    public int? FindScrolling(Picture before)
    {
        if (Width != before.Width || Height != before.Height)
        {
            throw new ArgumentException("The pictures differ in size.", nameof(before));
        }

        // Less than two lines say too little: a page can have the same line twice.
        const int minimumRows = 40;
        var background = MainColor();
        var empty = new Picture(1, 1, [(byte)background, (byte)(background >> 8), (byte)(background >> 16), 0]);
        var (best, distance) = (0L, (int?)null);
        for (var rows = 1; rows <= Height - minimumRows; rows++)
        {
            var (same, different) = (0L, 0L);
            for (var i = 0; i < (Height - rows) * Width * 4; i += 4)
            {
                var j = i + (rows * Width * 4);
                if (Differs(Pixels, i, before.Pixels, j))
                {
                    different++;
                }
                else if (Differs(Pixels, i, empty.Pixels, 0))
                {
                    same++;
                }
            }

            // Lines cut off in one of the pictures have no emphasis there, so a little may be different.
            if (same > 9 * different && same - different > best)
            {
                (best, distance) = (same - different, rows);
            }
        }

        return distance;
    }

    /// <summary>The colour of most pixels, as 0xRRGGBB.</summary>
    public int MainColor()
    {
        var counts = new Dictionary<int, int>();
        for (var i = 0; i < Pixels.Length; i += 4)
        {
            var color = (Pixels[i + 2] << 16) | (Pixels[i + 1] << 8) | Pixels[i];
            counts[color] = counts.GetValueOrDefault(color) + 1;
        }

        return counts.MaxBy(entry => entry.Value).Key;
    }

    /// <summary>Where the pictures differ: the number of pixels, their outline and how they are spread.</summary>
    /// <param name="other">A picture of the same size.</param>
    /// <param name="left">Left edge of the text area in the picture.</param>
    /// <param name="top">Its top edge.</param>
    /// <param name="right">Its right edge.</param>
    /// <param name="bottom">Its bottom edge.</param>
    public string DescribeDifference(Picture other, int left, int top, int right, int bottom)
    {
        if (Width != other.Width || Height != other.Height)
        {
            return $"the sizes differ: {Width} x {Height} and {other.Width} x {other.Height}";
        }

        const int edge = 10;
        var (count, inText, atEdge) = (0, 0, 0);
        var (minX, minY, maxX, maxY) = (Width, Height, -1, -1);
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                if (!DiffersAt(other, ((y * Width) + x) * 4))
                {
                    continue;
                }

                count++;
                inText += x >= left && x < right && y >= top && y < bottom ? 1 : 0;
                atEdge += x < edge || y < edge || x >= Width - edge || y >= Height - edge ? 1 : 0;
                (minX, minY, maxX, maxY) = (Math.Min(minX, x), Math.Min(minY, y), Math.Max(maxX, x), Math.Max(maxY, y));
            }
        }

        return count == 0
            ? "no pixel differs"
            : $"{count} of {Width * Height} pixels differ, from {minX},{minY} to {maxX},{maxY}; "
                + $"{inText} in the text area {left},{top} to {right},{bottom}; {atEdge} within {edge} pixels of the edge";
    }

    private bool DiffersAt(Picture other, int i) => Differs(Pixels, i, other.Pixels, i);

    private static bool Differs(byte[] first, int i, byte[] second, int j) =>
        Math.Abs(first[i] - second[j]) > Tolerance
        || Math.Abs(first[i + 1] - second[j + 1]) > Tolerance
        || Math.Abs(first[i + 2] - second[j + 2]) > Tolerance;
}

/// <summary>A colour that has to be in a picture before it can be used.</summary>
/// <param name="What">What has this colour.</param>
/// <param name="Value">The colour as 0xRRGGBB.</param>
/// <param name="MinimumShare">Share of all pixels, from 0 to 1; well below what the finished content has.</param>
internal sealed record ExpectedColor(string What, int Value, double MinimumShare);
