using System.ComponentModel;
using System.Runtime.InteropServices;
using BoldingText.App.Overlay;
using BoldingText.Core.Geometry;
using BoldingText.Core.Regions;
using BoldingText.Core.Targets;
using BoldingText.Core.Tracking;

namespace BoldingText.App.Interop;

internal static class NativeMethods
{
    public const int WmHotkey = 0x0312;
    public const int WmMouseActivate = 0x0021;
    public const int WmNcHitTest = 0x0084;
    public const int HtTransparent = -1;
    public const int MaNoActivate = 3;

    public const uint EventSystemForeground = 0x0003;
    public const uint EventObjectReorder = 0x8004;
    public const uint EventObjectLocationChange = 0x800B;
    public const uint EventObjectNameChange = 0x800C;
    public const uint EventObjectValueChange = 0x800E;
    public const uint EventObjectContentScrolled = 0x8015;
    public const int ObjectCaret = -8;
    public const int ObjectCursor = -9;

    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x00000020;
    private const long WsExToolWindow = 0x00000080;
    private const long WsExLayered = 0x00080000;
    private const long WsExNoActivate = 0x08000000;

    private const long WsExTopmost = 0x00000008;

    private const uint GwHwndPrevious = 3;
    private const uint GaRootOwner = 3;
    private const int DwmwaCloaked = 14;

    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoOwnerZOrder = 0x0200;
    private static readonly nint HwndTop = 0;
    private static readonly nint HwndTopmost = -1;
    private static readonly nint HwndNoTopmost = -2;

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

    /// <summary>Moves a window to a place in physical pixels without activating it.</summary>
    public static void MoveTo(nint window, double x, double y) => SetWindowPos(
        window, 0, (int)x, (int)y, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate | SwpNoOwnerZOrder);

    /// <summary>
    /// Puts a window directly above another one, which may belong to another program. Neither becomes active.
    /// </summary>
    public static void PlaceAbove(nint window, nint target)
    {
        const uint flags = SwpNoMove | SwpNoSize | SwpNoActivate | SwpNoOwnerZOrder;

        // Windows that stay on top form a group of their own; both have to be in the same one.
        var topmost = IsTopmost(target);
        if (IsTopmost(window) != topmost)
        {
            SetWindowPos(window, topmost ? HwndTopmost : HwndNoTopmost, 0, 0, 0, 0, flags);
        }

        var above = GetWindow(target, GwHwndPrevious);
        if (above != window)
        {
            SetWindowPos(window, above == 0 ? HwndTop : above, 0, 0, 0, 0, flags);
        }
    }

    /// <summary>The windows above a window, starting directly above it.</summary>
    public static IEnumerable<StackedWindow> GetWindowsAbove(nint window)
    {
        // The order can change meanwhile; the limit rules out an endless walk.
        var above = GetWindow(window, GwHwndPrevious);
        for (var count = 0; above != 0 && count < 2000; count++)
        {
            var bounds = GetBounds(above) ?? default;
            yield return new StackedWindow(
                above, IsShown(above) && !bounds.IsEmpty, bounds, OverlayWindow.IsOverlay(above));
            above = GetWindow(above, GwHwndPrevious);
        }
    }

    /// <summary>Whether a window can be seen: not hidden, not minimised, not on another virtual desktop.</summary>
    public static bool IsShown(nint window) => IsWindowVisible(window)
        && !IsIconic(window)
        && !(DwmGetWindowAttribute(window, DwmwaCloaked, out var cloaked, sizeof(int)) == 0 && cloaked != 0);

    public static FrontWindow DescribeFront()
    {
        var window = GetForegroundWindow();
        _ = GetWindowThreadProcessId(window, out var process);
        return new FrontWindow(
            window, GetAncestor(window, GaRootOwner), process == Environment.ProcessId, IsShell(window), IsShown(window));
    }

    /// <summary>Tells a window from a later one with the same number; null if it is closed.</summary>
    public static WindowId? GetId(nint window) =>
        GetWindowThreadProcessId(window, out var process) != 0 ? new WindowId(window, process) : null;

    /// <summary>Time since the last input from keyboard, mouse or touch, in any program.</summary>
    public static TimeSpan GetTimeSinceInput()
    {
        var info = new LastInputInfo { Size = Marshal.SizeOf<LastInputInfo>() };

        // Both count milliseconds in 32 bits and start again at 0 after 49 days; the difference is right anyway.
        return GetLastInputInfo(ref info)
            ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.Time))
            : TimeSpan.Zero;
    }

    /// <summary>Whether the window belongs to the desktop: the taskbar, the start menu, the task switcher.</summary>
    public static bool IsShell(nint window) => GetClass(window) is
        "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "NotifyIconOverflowWindow"
        or "TopLevelWindowForOverflowXamlIsland" or "XamlExplorerHostIslandWindow" or "MultitaskingViewFrame"
        or "ForegroundStaging" or "Windows.UI.Core.CoreWindow";

    public static string GetClass(nint window)
    {
        var name = new char[256];
        return new string(name, 0, GetClassName(window, name, name.Length));
    }

    /// <summary>The text cursor of the window's program on the screen; empty if it has none or draws it itself.</summary>
    public static PixelRect GetCaret(nint window)
    {
        var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
        var corner = default(NativePoint);
        if (!GetGUIThreadInfo(GetWindowThreadProcessId(window, out _), ref info)
            || info.CaretWindow == 0
            || !ClientToScreen(info.CaretWindow, ref corner))
        {
            return default;
        }

        var caret = info.Caret;
        return new PixelRect(
            corner.X + caret.Left, corner.Y + caret.Top, caret.Right - caret.Left, caret.Bottom - caret.Top);
    }

    /// <summary>The title of a window. Only to be compared, never to be shown or logged: it can be private.</summary>
    public static string GetTitle(nint window)
    {
        var title = new char[512];
        return new string(title, 0, GetWindowText(window, title, title.Length));
    }

    public static PixelRect? GetBounds(nint window) => GetWindowRect(window, out var rect)
        ? new PixelRect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top)
        : null;

    /// <summary>The window without title bar and borders, on the screen.</summary>
    public static PixelRect GetContentBounds(nint window)
    {
        var corner = default(NativePoint);
        return GetClientRect(window, out var rect) && ClientToScreen(window, ref corner)
            ? new PixelRect(corner.X, corner.Y, rect.Right, rect.Bottom)
            : default;
    }

    /// <summary>All monitors together.</summary>
    public static PixelRect GetVirtualScreen()
    {
        const int left = 76, top = 77, width = 78, height = 79;
        return new PixelRect(GetSystemMetrics(left), GetSystemMetrics(top), GetSystemMetrics(width), GetSystemMetrics(height));
    }

    /// <summary>The place of the mouse pointer in physical pixels.</summary>
    public static (double X, double Y) GetPointer() => GetCursorPos(out var point) ? (point.X, point.Y) : (0, 0);

    /// <summary>
    /// Whether a program has asked Windows to keep its window out of pictures of the screen. Windows does not answer for
    /// every window; the picture is black then, so there is nothing to read in it either.
    /// </summary>
    public static bool IsKeptOutOfPictures(nint window) =>
        GetWindowDisplayAffinity(window, out var affinity) && affinity != 0;

    public static double GetScale(nint window)
    {
        var dpi = GetDpiForWindow(window);
        return dpi == 0 ? 1 : dpi / 96.0;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetForegroundWindow(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsIconic(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindow(nint window);

    [DllImport("user32.dll")]
    public static extern nint GetForegroundWindow();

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
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(nint window, out NativeRect rect);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowDisplayAffinity(nint window, out uint affinity);

    private static bool IsTopmost(nint window) => (GetWindowLongPtr(window, GwlExStyle) & (nint)WsExTopmost) != 0;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint window, uint relation);

    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, [Out] char[] name, int size);

    [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(nint window, [Out] char[] text, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);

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

    /// <summary>Lets the instance that is already running bring its window to the front.</summary>
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool AllowSetForegroundWindow(int process);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DestroyIcon(nint icon);

    [DllImport("user32.dll")]
    private static extern nint GetAncestor(nint window, uint relation);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLastInputInfo(ref LastInputInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public int Size;
        public uint Time;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClientToScreen(nint window, ref NativePoint point);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public int Size;
        public uint Flags;
        public nint Active;
        public nint Focus;
        public nint Capture;
        public nint MenuOwner;
        public nint MoveSize;
        public nint CaretWindow;
        public NativeRect Caret;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
