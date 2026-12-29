namespace BoldingText.App.Interop;

/// <summary>
/// Reports when a program shows a window, such as a dialog, a list or a tooltip. It can lie above the program's main window.
/// Create and dispose it on a thread with a message loop.
/// </summary>
internal sealed class ShownWindowWatcher : IDisposable
{
    private readonly NativeMethods.WinEventCallback _callback;
    private readonly nint _hook;

    public ShownWindowWatcher(uint process, Action shown)
    {
        // Object 0 is a window itself; others are parts of its content. Held in a field because Windows keeps only a pointer.
        _callback = (_, _, window, objectId, childId, _, _) =>
        {
            if (window != 0 && objectId == 0 && childId == 0)
            {
                shown();
            }
        };
        _hook = NativeMethods.SetWinEventHook(
            NativeMethods.EventObjectShow, NativeMethods.EventObjectShow, 0, _callback, process, 0, flags: 0);
    }

    public void Dispose()
    {
        if (_hook != 0)
        {
            NativeMethods.UnhookWinEvent(_hook);
        }
    }
}

/// <summary>Reports when another window comes to the front. Create and dispose it on a thread with a message loop.</summary>
internal sealed class ForegroundWatcher : IDisposable
{
    private readonly NativeMethods.WinEventCallback _callback;
    private readonly nint _hook;

    public ForegroundWatcher(Action changed)
    {
        // Held in a field because Windows keeps only a pointer to it.
        _callback = (_, _, _, _, _, _, _) => changed();
        _hook = NativeMethods.SetWinEventHook(
            NativeMethods.EventSystemForeground, NativeMethods.EventSystemForeground, 0, _callback, 0, 0, flags: 0);
    }

    public void Dispose()
    {
        if (_hook != 0)
        {
            NativeMethods.UnhookWinEvent(_hook);
        }
    }
}

/// <summary>
/// Reports when somebody takes hold of a scroll bar of Windows. Browsers draw their own and do not tell. Create and dispose it
/// on a thread with a message loop.
/// </summary>
internal sealed class ScrollBarWatcher : IDisposable
{
    private readonly NativeMethods.WinEventCallback _callback;
    private readonly nint _hook;

    public ScrollBarWatcher(Action<nint> started)
    {
        // Held in a field because Windows keeps only a pointer to it.
        _callback = (_, _, window, _, _, _, _) => started(window);
        _hook = NativeMethods.SetWinEventHook(
            NativeMethods.EventSystemScrollingStart, NativeMethods.EventSystemScrollingStart, 0, _callback, 0, 0, flags: 0);
    }

    public void Dispose()
    {
        if (_hook != 0)
        {
            NativeMethods.UnhookWinEvent(_hook);
        }
    }
}
