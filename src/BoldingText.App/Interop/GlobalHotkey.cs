using System.Windows.Input;
using System.Windows.Interop;

namespace BoldingText.App.Interop;

/// <summary>A system-wide keyboard shortcut. Create and dispose it on the UI thread.</summary>
internal sealed class GlobalHotkey : IDisposable
{
    private const int Id = 1;
    private const uint ModNoRepeat = 0x4000;
    private static readonly nint MessageOnlyParent = -3;

    private readonly HwndSource _source;
    private readonly Action _pressed;

    /// <summary>
    /// Registers the shortcut. Combinations with Ctrl+Alt are best avoided:
    /// on many keyboard layouts they equal AltGr and type characters.
    /// </summary>
    public GlobalHotkey(ModifierKeys modifiers, Key key, Action pressed)
    {
        _pressed = pressed;
        _source = new HwndSource(new HwndSourceParameters("Hotkey") { ParentWindow = MessageOnlyParent, WindowStyle = 0 });
        _source.AddHook(OnMessage);

        // The values of ModifierKeys are those of the MOD_ constants.
        IsRegistered = NativeMethods.RegisterHotKey(
            _source.Handle, Id, (uint)modifiers | ModNoRepeat, (uint)KeyInterop.VirtualKeyFromKey(key));
    }

    /// <summary>False if another program already uses the shortcut.</summary>
    public bool IsRegistered { get; }

    public void Dispose()
    {
        if (IsRegistered)
        {
            NativeMethods.UnregisterHotKey(_source.Handle, Id);
        }

        _source.Dispose();
    }

    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == NativeMethods.WmHotkey && wParam == Id)
        {
            handled = true;
            _pressed();
        }

        return 0;
    }
}
