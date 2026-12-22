namespace BoldingText.App.Interop;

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
