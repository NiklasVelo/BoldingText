namespace BoldingText.Core.Imaging;

public readonly record struct Rgb(byte R, byte G, byte B)
{
    /// <summary>Reads a Windows COLORREF (0x00BBGGRR).</summary>
    public static Rgb FromColorRef(int value) => new((byte)value, (byte)(value >> 8), (byte)(value >> 16));

    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";

    /// <summary>Largest difference of a colour channel, from 0 to 255.</summary>
    public int DistanceTo(Rgb other) =>
        Math.Max(Math.Abs(R - other.R), Math.Max(Math.Abs(G - other.G), Math.Abs(B - other.B)));
}
