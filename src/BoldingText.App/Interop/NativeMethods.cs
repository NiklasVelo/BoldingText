using System.ComponentModel;
using System.Runtime.InteropServices;
using BoldingText.App.Overlay;
using BoldingText.Core.Geometry;
using BoldingText.Core.Targets;
using BoldingText.Core.Tracking;

namespace BoldingText.App.Interop;

internal static class NativeMethods
{
    public const int WmInput = 0x00FF;
    public const int WmHotkey = 0x0312;
    public const int WmMouseActivate = 0x0021;
    public const int WmNcHitTest = 0x0084;
    public const int HtTransparent = -1;
    public const int MaNoActivate = 3;

    public const uint EventSystemForeground = 0x0003;
    public const uint EventSystemScrollingStart = 0x0012;
    public const uint EventObjectShow = 0x8002;
    public const uint EventObjectLocationChange = 0x800B;

    /// <summary>The number directly after <see cref="EventObjectLocationChange"/>.</summary>
    public const uint EventObjectNameChange = 0x800C;

    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x00000020;
    private const long WsExToolWindow = 0x00000080;
    private const long WsExLayered = 0x00080000;
    private const long WsExNoActivate = 0x08000000;

    private const long WsExTopmost = 0x00000008;
    private const int GwlStyle = -16;
    private const long WsCaption = 0x00C00000;

    private const uint GwHwndPrevious = 3;
    private const uint GwOwner = 4;
    private const uint LeftOutOfPictures = 0x11;
    private const int DwmwaExtendedFrameBounds = 9;
    private const int DwmwaCloaked = 14;
    private const uint LwaAlpha = 0x02;
    private const uint GaRoot = 2;

    private const uint RidInput = 0x10000003;
    private const uint RidevRemove = 0x00000001;
    private const uint RidevInputSink = 0x00000100;
    private const ushort GenericDesktop = 1;
    private const ushort Mouse = 2;
    private const ushort Keyboard = 6;
    private const uint RimTypeMouse = 0;
    private const uint RimTypeKeyboard = 1;
    private const ushort RiMouseWheel = 0x0400;
    private const ushort RiMouseHorizontalWheel = 0x0800;
    private const ushort RiKeyBreak = 0x0001;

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

    /// <summary>
    /// Puts a window below all others that always stay on top, but above everything else. No click on another window can
    /// bring that above it. Does not become active.
    /// </summary>
    /// <param name="window">A window of this app.</param>
    /// <param name="target">The first window that does not stay on top.</param>
    /// <returns>False if Windows has not done so.</returns>
    public static bool PlaceOnTop(nint window, nint target)
    {
        const uint flags = SwpNoMove | SwpNoSize | SwpNoActivate | SwpNoOwnerZOrder;
        if (!IsTopmost(window))
        {
            SetWindowPos(window, HwndTopmost, 0, 0, 0, 0, flags);
        }

        // Hidden windows can lie directly above the target. Below one of them, it would leave the group again.
        var above = GetWindow(target, GwHwndPrevious);
        for (var i = 0; above != 0 && !IsTopmost(above) && i < 1000; i++)
        {
            above = GetWindow(above, GwHwndPrevious);
        }

        if (above != 0 && above != window && IsTopmost(above))
        {
            SetWindowPos(window, above, 0, 0, 0, 0, flags);
        }

        return IsTopmost(window);
    }

    /// <summary>All windows that can be seen, from the top one to the lowest.</summary>
    public static IReadOnlyList<StackedWindow> GetWindows()
    {
        var found = new List<StackedWindow>();
        EnumWindows(
            (window, _) =>
            {
                if (IsShown(window) && GetVisibleBounds(window) is { IsEmpty: false } bounds)
                {
                    found.Add(new StackedWindow(window, true, bounds, IsLayer(window), IsTopmost(window)));
                }

                return true;
            },
            0);
        return found;

        // Some programs lay a window over the whole screen through which everything can be seen and clicked. This app does.
        static bool IsLayer(nint window)
        {
            const long layer = WsExLayered | WsExTransparent;
            var style = GetWindowLongPtr(window, GwlExStyle);
            return OverlayWindow.IsOverlay(window)
                || ((style & layer) == layer && !IsOwn(window))
                || ((style & (nint)WsExLayered) != 0 && IsFadedOut(window));
        }
    }

    /// <param name="window">A window from <see cref="GetWindows"/>.</param>
    /// <param name="sample">The window of this app with the sample text, or 0. It is treated like that of another program.</param>
    public static WindowFacts Describe(StackedWindow window, nint sample) => new(
        window,
        IsOwn(window.Handle) && window.Handle != sample,
        IsShell(window.Handle),
        (GetWindowLongPtr(window.Handle, GwlExStyle) & (nint)WsExToolWindow) != 0,
        (GetWindowLongPtr(window.Handle, GwlStyle) & (nint)WsCaption) == (nint)WsCaption,
        GetWindow(window.Handle, GwOwner) != 0);

    /// <summary>Whether a window can be seen: not hidden, not minimised, not on another virtual desktop.</summary>
    public static bool IsShown(nint window) => IsWindowVisible(window)
        && !IsIconic(window)
        && !(DwmGetWindowAttribute(window, DwmwaCloaked, out var cloaked, sizeof(int)) == 0 && cloaked != 0);

    public static bool IsOwn(nint window)
    {
        _ = GetWindowThreadProcessId(window, out var process);
        return process == Environment.ProcessId;
    }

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
    private static bool IsShell(nint window) => GetClass(window) is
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

    /// <summary>
    /// The part of a window that people see. Its rectangle also has invisible borders of some pixels at three sides, and what
    /// lies below them is not covered.
    /// </summary>
    private static PixelRect? GetVisibleBounds(nint window)
    {
        if (GetBounds(window) is not { } bounds)
        {
            return null;
        }

        var frame = DwmGetWindowAttribute(window, DwmwaExtendedFrameBounds, out NativeRect rect, Marshal.SizeOf<NativeRect>()) == 0
            ? new PixelRect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top).Intersect(bounds)
            : default;
        return frame.IsEmpty ? bounds : frame;
    }

    /// <summary>Some programs keep a small window open and only make it fully transparent, as for a hint that has gone.</summary>
    private static bool IsFadedOut(nint window) =>
        GetLayeredWindowAttributes(window, out _, out var opacity, out var flags) && (flags & LwaAlpha) != 0 && opacity == 0;

    /// <summary>The place of the mouse pointer on the screen.</summary>
    public static (int X, int Y)? GetPointer() => GetCursorPos(out var point) ? (point.X, point.Y) : null;

    /// <summary>The window of a program to which a control belongs.</summary>
    public static nint GetTopLevel(nint window) => GetAncestor(window, GaRoot);

    /// <summary>Has Windows send copies of all mouse and keyboard input to a window. The input itself goes its usual way.</summary>
    /// <returns>False if Windows does not do that.</returns>
    public static bool WatchInput(nint window) => RegisterRawInputDevices(
        [
            new RawInputDevice { UsagePage = GenericDesktop, Usage = Mouse, Flags = RidevInputSink, Target = window },
            new RawInputDevice { UsagePage = GenericDesktop, Usage = Keyboard, Flags = RidevInputSink, Target = window },
        ],
        2,
        Marshal.SizeOf<RawInputDevice>());

    public static void StopWatchingInput() => RegisterRawInputDevices(
        [
            new RawInputDevice { UsagePage = GenericDesktop, Usage = Mouse, Flags = RidevRemove },
            new RawInputDevice { UsagePage = GenericDesktop, Usage = Keyboard, Flags = RidevRemove },
        ],
        2,
        Marshal.SizeOf<RawInputDevice>());

    /// <summary>Reads a message about input. Only turns of the wheel and pressed keys are told.</summary>
    public static bool TryGetInput(nint message, out InputFacts facts)
    {
        facts = default;
        var size = (uint)Marshal.SizeOf<RawInput>();
        var read = GetRawInputData(message, RidInput, out var input, ref size, Marshal.SizeOf<RawInputHeader>());
        if (read is 0 or uint.MaxValue)
        {
            return false;
        }

        if (input.Header.Type == RimTypeMouse && (input.MouseButtons & (RiMouseWheel | RiMouseHorizontalWheel)) != 0)
        {
            facts = new InputFacts(true, (input.MouseButtons & RiMouseHorizontalWheel) != 0, input.WheelDelta, 0);
            return true;
        }

        if (input.Header.Type == RimTypeKeyboard && (input.KeyFlags & RiKeyBreak) == 0)
        {
            facts = new InputFacts(false, false, 0, input.VirtualKey);
            return true;
        }

        return false;
    }

    /// <summary>The window without title bar and borders, on the screen.</summary>
    public static PixelRect GetContentBounds(nint window)
    {
        var corner = default(NativePoint);
        return GetClientRect(window, out var rect) && ClientToScreen(window, ref corner)
            ? new PixelRect(corner.X, corner.Y, rect.Right, rect.Bottom)
            : default;
    }

    /// <summary>
    /// Keeps a window of this app out of all pictures of the screen, or shows it in them again. People see it in any case.
    /// </summary>
    /// <returns>False if Windows cannot do that.</returns>
    public static bool SetLeftOutOfPictures(nint window, bool isLeftOut) =>
        SetWindowDisplayAffinity(window, isLeftOut ? LeftOutOfPictures : 0);

    /// <summary>Waits until Windows has put the next picture on the screen.</summary>
    public static void WaitForNextPicture() => _ = DwmFlush();

    /// <summary>
    /// Whether a program has asked Windows to keep its window out of pictures of the screen. Then there is nothing to read
    /// in them, or something else that lies behind it.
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
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowDisplayAffinity(nint window, uint affinity);

    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();

    private delegate bool WindowCallback(nint window, nint parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(WindowCallback callback, nint parameter);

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

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint window, int attribute, out NativeRect value, int size);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLayeredWindowAttributes(nint window, out uint colorKey, out byte opacity, out uint flags);

    [DllImport("user32.dll")]
    private static extern nint GetAncestor(nint window, uint kind);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterRawInputDevices(RawInputDevice[] devices, uint count, int size);

    [DllImport("user32.dll")]
    private static extern uint GetRawInputData(nint input, uint command, out RawInput data, ref uint size, int headerSize);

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
    private struct RawInputDevice
    {
        public ushort UsagePage;
        public ushort Usage;
        public uint Flags;
        public nint Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputHeader
    {
        public uint Type;
        public uint Size;
        public nint Device;
        public nint Parameter;
    }

    /// <summary>
    /// The header takes 24 bytes in a 64-bit program. Mouse and keyboard share the place behind it.
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = 48)]
    private struct RawInput
    {
        [FieldOffset(0)]
        public RawInputHeader Header;

        [FieldOffset(28)]
        public ushort MouseButtons;

        [FieldOffset(30)]
        public short WheelDelta;

        [FieldOffset(26)]
        public ushort KeyFlags;

        [FieldOffset(30)]
        public ushort VirtualKey;
    }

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
