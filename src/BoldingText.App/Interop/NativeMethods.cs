using System.ComponentModel;
using System.Runtime.InteropServices;
using BoldingText.Core.Geometry;

namespace BoldingText.App.Interop;

internal static class NativeMethods
{
    public const int WmHotkey = 0x0312;
    public const int WmMouseActivate = 0x0021;
    public const int WmNcHitTest = 0x0084;
    public const int HtTransparent = -1;
    public const int MaNoActivate = 3;

    public const uint EventObjectLocationChange = 0x800B;

    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x00000020;
    private const long WsExToolWindow = 0x00000080;
    private const long WsExLayered = 0x00080000;
    private const long WsExNoActivate = 0x08000000;

    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoOwnerZOrder = 0x0200;

    public delegate void WinEventCallback(
        nint hook, uint eventType, nint window, int objectId, int childId, uint thread, uint time);

    /// <summary>Lets mouse input through to the window below and keeps the window from ever becoming active.</summary>
    public static void MakeClickThrough(nint window)
    {
        var style = GetWindowLongPtr(window, GwlExStyle);
        var wanted = style | (nint)(WsExTransparent | WsExToolWindow | WsExLayered | WsExNoActivate);

        Marshal.SetLastPInvokeError(0);
        if (SetWindowLongPtr(window, GwlExStyle, wanted) == 0 && Marshal.GetLastPInvokeError() != 0)
        {
            throw new Win32Exception();
        }
    }

    /// <summary>Places a window in physical pixels without activating it.</summary>
    public static void Place(nint window, PixelRect bounds) => SetWindowPos(
        window,
        0,
        (int)bounds.Left,
        (int)bounds.Top,
        (int)bounds.Width,
        (int)bounds.Height,
        SwpNoZOrder | SwpNoActivate | SwpNoOwnerZOrder);

    public static PixelRect? GetBounds(nint window) => GetWindowRect(window, out var rect)
        ? new PixelRect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top)
        : null;

    public static double GetScale(nint window)
    {
        var dpi = GetDpiForWindow(window);
        return dpi == 0 ? 1 : dpi / 96.0;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsIconic(nint window);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    [DllImport("user32.dll")]
    public static extern nint SetWinEventHook(
        uint eventMin, uint eventMax, nint module, WinEventCallback callback, uint process, uint thread, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnhookWinEvent(nint hook);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnregisterHotKey(nint window, int id);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint window, out NativeRect rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        nint window, nint insertAfter, int x, int y, int width, int height, uint flags);

    // The app is 64-bit only; the names without "Ptr" would be needed for 32-bit.
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern nint SetWindowLongPtr(nint window, int index, nint value);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
