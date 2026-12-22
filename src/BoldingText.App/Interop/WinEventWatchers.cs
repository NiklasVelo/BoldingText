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

/// <summary>
/// Reports that something in a program may have changed: a value, a name, or the elements themselves. Classic edit
/// controls and browsers send these events while typing and loading. They cost nothing while nothing happens. They say
/// neither what has changed nor that it matters, so they are only a reason to look.
/// </summary>
internal sealed class ContentEventWatcher : IDisposable
{
    private readonly NativeMethods.WinEventCallback _callback;
    private readonly List<nint> _hooks = [];

    public ContentEventWatcher(uint process, Action changed)
    {
        _callback = (_, _, _, objectId, _, _, _) =>
        {
            if (objectId is not (NativeMethods.ObjectCaret or NativeMethods.ObjectCursor))
            {
                changed();
            }
        };

        // One hook each: the events in between, such as every move of the mouse pointer, would be many.
        foreach (var type in new[]
        {
            NativeMethods.EventObjectReorder,
            NativeMethods.EventObjectNameChange,
            NativeMethods.EventObjectValueChange,
            NativeMethods.EventObjectContentScrolled,
        })
        {
            var hook = NativeMethods.SetWinEventHook(type, type, 0, _callback, process, 0, flags: 0);
            if (hook != 0)
            {
                _hooks.Add(hook);
            }
        }
    }

    public void Dispose()
    {
        foreach (var hook in _hooks)
        {
            NativeMethods.UnhookWinEvent(hook);
        }

        _hooks.Clear();
    }
}
