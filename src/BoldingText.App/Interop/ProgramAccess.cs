using System.Runtime.InteropServices;

namespace BoldingText.App.Interop;

/// <summary>
/// Finds out whether the answers of UI Automation about a window come from its program. If Windows may not ask a program, or
/// gets no reply, it answers itself with a bare window, which looks like a program that says nothing.
/// </summary>
internal static class ProgramAccess
{
    private const int MaximumThreads = 20;
    private const uint AnswerLimit = 500;

    private delegate bool WindowCallback(nint window, nint parameter);

    /// <summary>
    /// False if the program runs with more rights than this app, such as one started as administrator, or if Windows does
    /// not tell. Windows keeps UI Automation out of such programs.
    /// </summary>
    public static bool IsAskable(nint window)
    {
        _ = NativeMethods.GetWindowThreadProcessId(window, out var id);
        return GetLevel(id) is { } level && GetLevel((uint)Environment.ProcessId) is { } own && level <= own;
    }

    /// <summary>
    /// Whether the program reacts to messages, in every thread that owns a visible part of the window. Waits for a moment;
    /// never use it on a UI thread.
    /// </summary>
    public static bool IsAnswering(nint window)
    {
        var threads = new Dictionary<uint, nint> { [NativeMethods.GetWindowThreadProcessId(window, out _)] = window };
        EnumChildWindows(
            window,
            (child, _) =>
            {
                if (IsWindowVisible(child))
                {
                    threads.TryAdd(NativeMethods.GetWindowThreadProcessId(child, out var _), child);
                }

                return threads.Count <= MaximumThreads;
            },
            0);

        const uint nothing = 0;
        const uint giveUpIfHung = 2;
        return threads.Count <= MaximumThreads
            && threads.Values.All(part => SendMessageTimeout(part, nothing, 0, 0, giveUpIfHung, AnswerLimit, out _) != 0);
    }

    /// <summary>The integrity level of a process; null if Windows does not tell.</summary>
    private static uint? GetLevel(uint id)
    {
        const uint queryLimitedInformation = 0x1000;
        const uint tokenQuery = 8;
        const int integrityLevel = 25;
        var process = OpenProcess(queryLimitedInformation, false, id);
        if (process == 0)
        {
            return null;
        }

        nint token = 0;
        nint label = 0;
        try
        {
            if (!OpenProcessToken(process, tokenQuery, out token))
            {
                return null;
            }

            _ = GetTokenInformation(token, integrityLevel, 0, 0, out var size);
            if (size <= 0)
            {
                return null;
            }

            label = Marshal.AllocHGlobal(size);
            if (!GetTokenInformation(token, integrityLevel, label, size, out _))
            {
                return null;
            }

            // The label begins with a pointer to an identifier. The level is the last part of that.
            var identifier = Marshal.ReadIntPtr(label);
            var count = Marshal.ReadByte(GetSidSubAuthorityCount(identifier));
            return count == 0 ? null : (uint)Marshal.ReadInt32(GetSidSubAuthority(identifier, count - 1u));
        }
        finally
        {
            Marshal.FreeHGlobal(label);
            if (token != 0)
            {
                CloseHandle(token);
            }

            CloseHandle(process);
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumChildWindows(nint window, WindowCallback callback, nint parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern nint SendMessageTimeout(
        nint window, uint message, nint first, nint second, uint flags, uint milliseconds, out nint result);

    [DllImport("kernel32.dll")]
    private static extern nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint id);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(nint handle);

    [DllImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(nint process, uint access, out nint token);

    [DllImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetTokenInformation(nint token, int kind, nint information, int length, out int needed);

    [DllImport("advapi32.dll")]
    private static extern nint GetSidSubAuthorityCount(nint identifier);

    [DllImport("advapi32.dll")]
    private static extern nint GetSidSubAuthority(nint identifier, uint index);
}
