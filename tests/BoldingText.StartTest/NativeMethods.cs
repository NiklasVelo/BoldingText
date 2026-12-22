using System.ComponentModel;
using System.Runtime.InteropServices;

namespace BoldingText.StartTest;

internal static class NativeMethods
{
    public const long WsExTransparent = 0x00000020;
    public const long WsExLayered = 0x00080000;
    public const long WsExNoActivate = 0x08000000;

    private const int GwlExStyle = -20;
    private const uint GwHwndPrevious = 3;
    private const uint GwOwner = 4;
    private const uint GaRoot = 2;
    private const int SmCxScreen = 0;
    private const int SmCyScreen = 1;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private const uint SrcCopy = 0x00CC0020;
    private const uint InputMouse = 0;
    private const uint InputKeyboard = 1;
    private const uint KeyUp = 0x0002;
    private const uint MouseLeftDown = 0x0002;
    private const uint MouseLeftUp = 0x0004;
    private const uint MouseWheel = 0x0800;
    private const uint WmNull = 0x0000;
    private const uint WmClose = 0x0010;
    private const uint SmtoAbortIfHung = 0x0002;
    private const int SwMinimize = 6;
    private const int SwRestore = 9;
    private static readonly nint Topmost = -1;
    private static readonly nint NoTopmost = -2;
    private static readonly nint PerMonitorV2 = -4;

    private delegate bool EnumWindowsCallback(nint window, nint parameter);

    public static (int Width, int Height) ScreenSize => (GetSystemMetrics(SmCxScreen), GetSystemMetrics(SmCyScreen));

    /// <summary>Makes all coordinates physical pixels, as in the app.</summary>
    public static bool UsePhysicalPixels() => SetProcessDpiAwarenessContext(PerMonitorV2);

    public static long GetExtendedStyle(nint window) => GetWindowLongPtr(window, GwlExStyle);

    public static NativeRect GetBounds(nint window) =>
        GetWindowRect(window, out var rect) ? rect : throw new Win32Exception();

    /// <summary>
    /// The part of a window that it really draws. <see cref="GetBounds"/> also includes the invisible borders for
    /// resizing, through which whatever lies behind the window can be seen. The thin frame line is left out too: Windows
    /// draws it partly transparent.
    /// </summary>
    public static NativeRect GetVisibleBounds(nint window)
    {
        const int extendedFrameBounds = 9;
        const int line = 2;
        Marshal.ThrowExceptionForHR(
            DwmGetWindowAttribute(window, extendedFrameBounds, out var rect, Marshal.SizeOf<NativeRect>()));
        return new NativeRect(rect.Left + line, rect.Top + line, rect.Right - line, rect.Bottom - line);
    }

    /// <summary>Keeps other windows from covering the window. Windows it owns come along.</summary>
    public static void MoveToFront(nint window, int x, int y)
    {
        if (!SetWindowPos(window, Topmost, x, y, 0, 0, SwpNoSize | SwpNoActivate))
        {
            throw new Win32Exception();
        }
    }

    /// <summary>Lets other windows cover the window again after <see cref="MoveToFront"/>.</summary>
    public static void ReleaseFromFront(nint window)
    {
        if (!SetWindowPos(window, NoTopmost, 0, 0, 0, 0, SwpNoSize | SwpNoMove | SwpNoActivate))
        {
            throw new Win32Exception();
        }
    }

    /// <summary>Puts the window above all others once, without keeping it there.</summary>
    public static void Raise(nint window)
    {
        const uint flags = SwpNoSize | SwpNoMove | SwpNoActivate;
        if (!SetWindowPos(window, Topmost, 0, 0, 0, 0, flags) || !SetWindowPos(window, NoTopmost, 0, 0, 0, 0, flags))
        {
            throw new Win32Exception();
        }
    }

    public static void SetBounds(nint window, int x, int y, int width, int height)
    {
        const uint noOrder = 0x0004;
        if (!SetWindowPos(window, 0, x, y, width, height, SwpNoActivate | noOrder))
        {
            throw new Win32Exception();
        }
    }

    public static void Minimize(nint window) => ShowWindow(window, SwMinimize);

    public static void Restore(nint window) => ShowWindow(window, SwRestore);

    public static void Close(nint window) => PostMessage(window, WmClose, 0, 0);

    /// <summary>The visible windows above the given one, starting directly above it.</summary>
    public static List<nint> GetVisibleWindowsAbove(nint window)
    {
        var found = new List<nint>();
        for (var above = GetWindow(window, GwHwndPrevious); above != 0 && found.Count < 500; above = GetWindow(above, GwHwndPrevious))
        {
            if (IsWindowVisible(above) && GetWindowRect(above, out var rect) && rect.Right > rect.Left && rect.Bottom > rect.Top)
            {
                found.Add(above);
            }
        }

        return found;
    }

    /// <summary>All visible top-level windows of a process, or of all processes.</summary>
    public static List<nint> GetVisibleWindows(int? process = null)
    {
        var found = new List<nint>();
        EnumWindows(
            (window, parameter) =>
            {
                _ = GetWindowThreadProcessId(window, out var owner);
                if (IsWindowVisible(window) && (process is null || owner == process))
                {
                    found.Add(window);
                }

                return true;
            },
            0);
        return found;
    }

    public static int GetProcess(nint window)
    {
        _ = GetWindowThreadProcessId(window, out var process);
        return process;
    }

    public static nint GetOwner(nint window) => GetWindow(window, GwOwner);

    public static string GetClass(nint window)
    {
        var name = new char[256];
        return new string(name, 0, GetClassName(window, name, name.Length));
    }

    public static string GetTitle(nint window)
    {
        var title = new char[512];
        return new string(title, 0, GetWindowText(window, title, title.Length));
    }

    /// <summary>Whether the window handles messages within the given time.</summary>
    public static bool Answers(nint window, int milliseconds) =>
        SendMessageTimeout(window, WmNull, 0, 0, SmtoAbortIfHung, (uint)milliseconds, out _) != 0;

    public static void MovePointer(int x, int y)
    {
        if (!SetCursorPos(x, y))
        {
            throw new Win32Exception();
        }
    }

    /// <summary>Turns the mouse wheel towards the user, which scrolls down.</summary>
    public static void ScrollDown(int x, int y, int steps)
    {
        MovePointer(x, y);
        Send([new Input
        {
            Type = InputMouse,
            Data = new InputData { Mouse = new MouseInput { Flags = MouseWheel, Data = unchecked((uint)(-120 * steps)) } },
        }]);
    }

    /// <summary>The visible windows that belong to the given window.</summary>
    public static List<nint> GetOwnedWindows(nint owner)
    {
        var found = new List<nint>();
        EnumWindows(
            (window, _) =>
            {
                if (GetWindow(window, GwOwner) == owner && IsWindowVisible(window))
                {
                    found.Add(window);
                }

                return true;
            },
            0);
        return found;
    }

    /// <summary>The top-level window that a mouse click at this place would reach.</summary>
    public static nint GetWindowAt(int x, int y) => GetAncestor(WindowFromPoint(new NativePoint { X = x, Y = y }), GaRoot);

    /// <summary>Presses the keys in order and releases them in reverse order, like a real keyboard.</summary>
    public static void PressKeys(params ushort[] keys) => Send(
        [
            .. keys.Select(key => Keyboard(key, 0)),
            .. keys.Reverse().Select(key => Keyboard(key, KeyUp)),
        ]);

    public static void Click(int x, int y)
    {
        MovePointer(x, y);
        Send([Mouse(MouseLeftDown), Mouse(MouseLeftUp)]);
    }

    /// <summary>Draws a rectangle with the left mouse button held down, at the speed of a person.</summary>
    public static void Drag(NativeRect area)
    {
        const int pause = 80;
        MovePointer(area.Left, area.Top);
        Thread.Sleep(pause);
        Send([Mouse(MouseLeftDown)]);
        Thread.Sleep(pause);
        MovePointer((area.Left + area.Right) / 2, (area.Top + area.Bottom) / 2);
        Thread.Sleep(pause);
        MovePointer(area.Right, area.Bottom);
        Thread.Sleep(pause);
        Send([Mouse(MouseLeftUp)]);
    }

    /// <summary>Copies a part of the screen as it is shown, including transparent windows.</summary>
    public static Picture Capture(NativeRect area)
    {
        var width = area.Right - area.Left;
        var height = area.Bottom - area.Top;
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
            if (!BitBlt(memory, 0, 0, width, height, screen, area.Left, area.Top, SrcCopy))
            {
                throw new Win32Exception();
            }

            _ = GdiFlush();
            var pixels = new byte[width * height * 4];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            return new Picture(width, height, pixels) { Left = area.Left, Top = area.Top };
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

    private static Input Keyboard(ushort key, uint flags) => new()
    {
        Type = InputKeyboard,
        Data = new InputData { Keyboard = new KeyboardInput { VirtualKey = key, Flags = flags } },
    };

    private static Input Mouse(uint flags) => new()
    {
        Type = InputMouse,
        Data = new InputData { Mouse = new MouseInput { Flags = flags } },
    };

    private static void Send(Input[] inputs)
    {
        if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>()) != inputs.Length)
        {
            throw new Win32Exception();
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetProcessDpiAwarenessContext(nint context);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint window, int index);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint window, out NativeRect rect);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        nint window, nint insertAfter, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsCallback callback, nint parameter);

    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint window, uint relation);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindow(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsIconic(nint window);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint window, int attribute, out NativeRect value, int size);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnregisterHotKey(nint window, int id);

    [DllImport("user32.dll", EntryPoint = "GetDpiForWindow")]
    public static extern uint GetDpi(nint window);

    [DllImport("user32.dll")]
    public static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetForegroundWindow(nint window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out int process);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(nint window, int command);

    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(nint window, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern nint SendMessageTimeout(
        nint window, uint message, nint wParam, nint lParam, uint flags, uint timeout, out nint result);

    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, [Out] char[] name, int size);

    [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(nint window, [Out] char[] text, int size);

    [DllImport("user32.dll")]
    private static extern nint WindowFromPoint(NativePoint point);

    [DllImport("user32.dll")]
    private static extern nint GetAncestor(nint window, uint relation);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, [In] Input[] inputs, int size);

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
    internal record struct NativeRect(int Left, int Top, int Right, int Bottom);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputData Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)]
        public MouseInput Mouse;

        [FieldOffset(0)]
        public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X;
        public int Y;
        public uint Data;
        public uint Flags;
        public uint Time;
        public nint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public nint ExtraInfo;
    }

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
