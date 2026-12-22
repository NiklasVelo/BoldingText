using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Interop;
using System.Windows.Media;
using BoldingText.App.Interop;
using BoldingText.Core.Geometry;
using BoldingText.Core.Layout;

namespace BoldingText.App.Overlay;

/// <summary>
/// The transparent window above the text. If it has an owner, Windows keeps it directly above that window, below
/// everything that covers it, and hides both together. Above other programs it has none, and
/// <see cref="PageOverlay"/> keeps it in place.
/// </summary>
internal sealed class OverlayWindow : Window
{
    /// <summary>All open overlays. The order of windows is also asked for on worker threads.</summary>
    private static readonly ConcurrentDictionary<nint, bool> Open = [];

    private readonly SceneView _view = new();
    private nint _handle;

    public OverlayWindow(Window? owner = null)
    {
        Owner = owner;
        Title = string.Empty;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        IsHitTestVisible = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = 1;
        Height = 1;
        Content = _view;
    }

    public nint Handle => _handle;

    /// <summary>Whether a window is an overlay of this app. Can be asked on any thread.</summary>
    public static bool IsOverlay(nint window) => Open.ContainsKey(window);

    /// <summary>Whether anything is drawn.</summary>
    public bool IsDrawn => _view.IsDrawn;

    public double Scale => VisualTreeHelper.GetDpi(this).DpiScaleX;

    /// <summary>Moves the window to a place given in physical pixels.</summary>
    public void Place(PixelRect bounds) => NativeMethods.Place(_handle, bounds.Round());

    public void ShowScene(OverlayScene scene, WordRenderer renderer)
    {
        Place(scene.ScreenBounds);
        _view.Set(context =>
        {
            foreach (var word in scene.Words)
            {
                renderer.Draw(context, word, scene.FontSize);
            }
        });
    }

    public void ShowDrawing(Drawing drawing) => _view.Set(context => context.DrawDrawing(drawing));

    /// <summary>Makes the window fully transparent. It stays open, which avoids any effect on focus and order.</summary>
    public void Clear() => _view.Set(null);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        Open[_handle] = true;
        NativeMethods.MakeClickThrough(_handle);
        HwndSource.FromHwnd(_handle).AddHook(OnMessage);
    }

    protected override void OnClosed(EventArgs e)
    {
        // Windows can give the number to another window.
        Open.TryRemove(_handle, out _);
        base.OnClosed(e);
    }

    /// <summary>Hides the overlay from screen readers; they read the original.</summary>
    protected override AutomationPeer? OnCreateAutomationPeer() => null;

    private static nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        switch (message)
        {
            case NativeMethods.WmNcHitTest:
                handled = true;
                return NativeMethods.HtTransparent;
            case NativeMethods.WmMouseActivate:
                handled = true;
                return NativeMethods.MaNoActivate;
            default:
                return 0;
        }
    }

    private sealed class SceneView : FrameworkElement
    {
        private Action<DrawingContext>? _draw;

        public SceneView()
        {
            IsHitTestVisible = false;
            ClipToBounds = true;
            RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);

            // Transparent windows fall back to grey text; behind every word there is a solid mask, so this is safe.
            RenderOptions.SetClearTypeHint(this, ClearTypeHint.Enabled);
        }

        public bool IsDrawn => _draw is not null;

        public void Set(Action<DrawingContext>? draw)
        {
            if (draw is null && _draw is null)
            {
                return;
            }

            _draw = draw;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext) => _draw?.Invoke(drawingContext);
    }
}
