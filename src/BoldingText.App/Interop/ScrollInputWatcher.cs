using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using BoldingText.App.Automation;
using BoldingText.Core.Tracking;

namespace BoldingText.App.Interop;

/// <summary>
/// Tells when somebody turns the mouse wheel or presses a key that can scroll, in any program. Create and dispose it on the
/// UI thread; events arrive there.
/// </summary>
/// <remarks>
/// Windows sends this app a copy of the input ("raw input"). Unlike with a hook, the input does not pass through this app, so
/// it can be neither swallowed nor held up. A thread of its own takes it: a mouse can report a thousand moves a second. Of a
/// key, only <see cref="KeyMeaning"/> leaves that thread, and nothing is kept.
/// </remarks>
internal sealed class ScrollInputWatcher : IDisposable
{
    private static readonly nint MessageOnlyParent = -3;

    private readonly AutomationWorker _worker = new();
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly Action<ScrollInput, (int X, int Y)?> _scrolled;
    private readonly Action _typed;
    private HwndSource? _source;
    private bool _disposed;

    /// <param name="scrolled">With what, and the place of the mouse pointer if it was the wheel.</param>
    /// <param name="typed">Something was typed. What it was is not told.</param>
    public ScrollInputWatcher(Action<ScrollInput, (int X, int Y)?> scrolled, Action typed)
    {
        (_scrolled, _typed) = (scrolled, typed);
        IsWatching = _worker.RunAsync(() =>
        {
            _source = new HwndSource(new HwndSourceParameters("Scrolling") { ParentWindow = MessageOnlyParent, WindowStyle = 0 });
            _source.AddHook(OnMessage);
            return NativeMethods.WatchInput(_source.Handle);
        }).Result;
    }

    /// <summary>False if Windows does not send the input. Then scrolling is noticed only by the pictures.</summary>
    public bool IsWatching { get; }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        // Waits for the end: it holds for the whole app, and the next watcher may be about to begin.
        _disposed = true;
        _worker.RunAsync(() =>
        {
            NativeMethods.StopWatchingInput();
            _source?.Dispose();
            return true;
        }).Wait();
        _worker.Dispose();
    }

    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        // Not marked as handled: Windows frees the message afterwards.
        if (message != NativeMethods.WmInput || !NativeMethods.TryGetInput(lParam, out var input))
        {
            return 0;
        }

        if (input.IsWheel)
        {
            if (ScrollInputs.FromWheel(input.WheelDelta, input.IsSideways) is { } turned)
            {
                var place = NativeMethods.GetPointer();
                Send(() => _scrolled(turned, place));
            }
        }
        else if (input.PressedKey != 0)
        {
            switch (ScrollInputs.FromKey(input.PressedKey, out var pressed))
            {
                case KeyMeaning.Scroll:
                    Send(() => _scrolled(pressed, null));
                    break;
                case KeyMeaning.Typing:
                    Send(_typed);
                    break;
            }
        }

        return 0;
    }

    private void Send(Action action) => _dispatcher.BeginInvoke(DispatcherPriority.Send, () =>
    {
        if (!_disposed)
        {
            action();
        }
    });
}

/// <summary>What a message about input says, as far as it matters here.</summary>
/// <param name="IsWheel">Whether a wheel was turned.</param>
/// <param name="IsSideways">Whether that was the one for left and right.</param>
/// <param name="WheelDelta">How far.</param>
/// <param name="PressedKey">The key that was pressed; 0 if none was.</param>
internal readonly record struct InputFacts(bool IsWheel, bool IsSideways, int WheelDelta, int PressedKey)
{
    /// <summary>Holds a key, so it must not get into a log.</summary>
    public override string ToString() => nameof(InputFacts);
}
