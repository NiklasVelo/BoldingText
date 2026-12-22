namespace BoldingText.App.Interop;

/// <summary>
/// Reports moves and size changes of a window. Works for windows of other programs too.
/// Create and dispose it on a thread with a message loop; events arrive there.
/// </summary>
internal sealed class WindowLocationWatcher : IDisposable
{
    private readonly nint _window;
    private readonly Action _changed;

    // Held in a field because Windows keeps only a pointer to it.
    private readonly NativeMethods.WinEventCallback _callback;
    private readonly nint _hook;

    public WindowLocationWatcher(nint window, Action changed)
    {
        _window = window;
        _changed = changed;
        _callback = OnEvent;

        var thread = NativeMethods.GetWindowThreadProcessId(window, out var process);
        _hook = NativeMethods.SetWinEventHook(
            NativeMethods.EventObjectLocationChange,
            NativeMethods.EventObjectLocationChange,
            0,
            _callback,
            process,
            thread,
            flags: 0);
    }

    public void Dispose()
    {
        if (_hook != 0)
        {
            NativeMethods.UnhookWinEvent(_hook);
        }
    }

    private void OnEvent(nint hook, uint eventType, nint window, int objectId, int childId, uint thread, uint time)
    {
        // Object 0 is the window itself; others are the caret, the mouse pointer and controls.
        if (window == _window && objectId == 0 && childId == 0)
        {
            _changed();
        }
    }
}
