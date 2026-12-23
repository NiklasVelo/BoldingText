using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using BoldingText.App.Overlay;
using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;

namespace BoldingText.App.Interop;

/// <summary>Copies a part of the screen into memory. The copy is never stored anywhere else.</summary>
internal static class ScreenCapture
{
    private const uint SrcCopy = 0x00CC0020;

    /// <summary>
    /// Takes a picture of a window as people see it, but without the emphasis. Places in it are relative to the window.
    /// </summary>
    /// <returns>Null if the window has moved meanwhile.</returns>
    public static ScreenImage? TakeWindow(nint window) => TakeWindow(window, out _);

    /// <inheritdoc cref="TakeWindow(nint)"/>
    /// <param name="window">The window.</param>
    /// <param name="waited">For how long nothing was done but waiting until no overlay can be in the picture.</param>
    public static ScreenImage? TakeWindow(nint window, out TimeSpan waited)
    {
        waited = default;
        if (NativeMethods.GetBounds(window) is not { IsEmpty: false } bounds)
        {
            return null;
        }

        var started = Stopwatch.GetTimestamp();
        var (image, taking) = OverlayWindow.WithoutOverlays(() =>
        {
            var begin = Stopwatch.GetTimestamp();
            return (Take(bounds), Stopwatch.GetElapsedTime(begin));
        });
        waited = Stopwatch.GetElapsedTime(started) - taking;
        return NativeMethods.GetBounds(window) == bounds ? image.Offset(-image.Left, -image.Top) : null;
    }

    private static ScreenImage Take(PixelRect area)
    {
        var (left, top) = ((int)Math.Floor(area.Left), (int)Math.Floor(area.Top));
        var (width, height) = ((int)Math.Ceiling(area.Right) - left, (int)Math.Ceiling(area.Bottom) - top);
        var info = new BitmapInfo
        {
            Size = 40,
            Width = width,
            Height = -height, // Negative: the first row is the top one.
            Planes = 1,
            BitCount = 32,
        };

        nint screen = 0, memory = 0, bitmap = 0, previous = 0;
        try
        {
            screen = Require(GetDC(0));
            memory = Require(CreateCompatibleDC(screen));
            bitmap = Require(CreateDIBSection(screen, ref info, 0, out var bits, 0, 0));
            previous = Require(SelectObject(memory, bitmap));
            if (!BitBlt(memory, 0, 0, width, height, screen, left, top, SrcCopy))
            {
                throw new Win32Exception();
            }

            _ = GdiFlush();
            var pixels = GC.AllocateUninitializedArray<byte>(width * height * 4);
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            return new ScreenImage(left, top, width, height, pixels);
        }
        finally
        {
            if (previous != 0)
            {
                _ = SelectObject(memory, previous);
            }

            if (bitmap != 0)
            {
                _ = DeleteObject(bitmap);
            }

            if (memory != 0)
            {
                _ = DeleteDC(memory);
            }

            if (screen != 0)
            {
                _ = ReleaseDC(0, screen);
            }
        }
    }

    private static nint Require(nint handle) => handle != 0 ? handle : throw new Win32Exception();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint GetDC(nint window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint window, nint context);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint CreateCompatibleDC(nint context);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(nint context);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint CreateDIBSection(
        nint context, ref BitmapInfo info, uint usage, out nint bits, nint section, uint offset);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint SelectObject(nint context, nint item);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(nint item);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GdiFlush();

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BitBlt(
        nint target, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation);

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ColorsUsed;
        public uint ColorsImportant;
        public uint FirstColor;
    }
}
