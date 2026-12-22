using System.Windows.Interop;
using BoldingText.Core.Settings;

namespace BoldingText.App.Interop;

/// <summary>A system-wide keyboard shortcut. Create and dispose it on the UI thread.</summary>
internal sealed class GlobalHotkey : IDisposable
{
    private const int Id = 1;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModNoRepeat = 0x4000;
    private static readonly nint MessageOnlyParent = -3;

    private readonly HwndSource _source;
    private readonly Action _pressed;

    public GlobalHotkey(Shortcut shortcut, Action pressed)
    {
        Shortcut = shortcut;
        _pressed = pressed;
        _source = new HwndSource(new HwndSourceParameters("Hotkey") { ParentWindow = MessageOnlyParent, WindowStyle = 0 });
        _source.AddHook(OnMessage);
        var modifiers = shortcut.Modifiers == ShortcutModifiers.AltShift ? ModAlt | ModShift : ModControl | ModShift;
        IsRegistered = NativeMethods.RegisterHotKey(
            _source.Handle, Id, modifiers | ModNoRepeat, (uint)shortcut.VirtualKey);
    }

    public Shortcut Shortcut { get; }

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
