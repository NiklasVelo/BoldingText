using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Interop;
using System.Windows.Media;
using BoldingText.App.Interop;
using BoldingText.Core.Geometry;
using BoldingText.Core.Tracking;

namespace BoldingText.App.Overlay;

/// <summary>
/// The transparent window above the text. It has no owner: if it belonged to a window of another program, Windows would
/// join the input of both. <see cref="PageOverlay"/> keeps it in place.
/// </summary>
internal sealed class OverlayWindow : Window
{
    /// <summary>All open overlays. The order of windows is also asked for on worker threads.</summary>
    private static readonly ConcurrentDictionary<nint, bool> Open = [];

    private static readonly Lock Taking = new();

    /// <summary>
    /// If the overlays are shown in screenshots, they stay in them for at least this long at a time. Otherwise, a program
    /// that takes pictures could miss them for as long as this app has much to do.
    /// </summary>
    private static readonly TimeSpan ShownTime = TimeSpan.FromMilliseconds(120);

    private static volatile bool _showInScreenshots;
    private static long _shownSince;

    private readonly WordsView _view = new();
    private nint _handle;

    public OverlayWindow()
    {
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
        DpiChanged += (_, e) => _view.SetScale(e.NewDpi.DpiScaleX);
    }

    public nint Handle => _handle;

    /// <summary>
    /// Whether Windows can keep the overlay out of the pictures this app takes. Without that, it would have to disappear for
    /// each of them.
    /// </summary>
    public static bool IsSupported => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041);

    /// <summary>
    /// Whether Windows has done so for this one. If not, the app would take its own drawing for the original.
    /// </summary>
    public bool CanBeLeftOut { get; private set; }

    /// <summary>Whether a window is an overlay of this app. Can be asked on any thread.</summary>
    public static bool IsOverlay(nint window) => Open.ContainsKey(window);

    /// <summary>
    /// Normally, overlays are never in any picture of the screen. If the user wants them in screenshots, they are left out
    /// only for the moments in which this app takes its own.
    /// </summary>
    public static void ShowInScreenshots(bool show)
    {
        lock (Taking)
        {
            _showInScreenshots = show;
            foreach (var window in Open.Keys)
            {
                NativeMethods.SetLeftOutOfPictures(window, !show);
            }
        }
    }

    /// <summary>Takes a picture of the screen in which no overlay can be seen. Nothing changes for the user.</summary>
    public static T WithoutOverlays<T>(Func<T> take)
    {
        if (!_showInScreenshots)
        {
            return take();
        }

        // Not while holding the lock: the UI thread needs it to open an overlay.
        if (ShownTime - Stopwatch.GetElapsedTime(Interlocked.Read(ref _shownSince)) is var rest && rest > TimeSpan.Zero)
        {
            Thread.Sleep(rest);
        }

        lock (Taking)
        {
            var windows = Open.Keys.ToList();
            try
            {
                windows.ForEach(window => NativeMethods.SetLeftOutOfPictures(window, true));

                // The first picture may already have been under way.
                NativeMethods.WaitForNextPicture();
                NativeMethods.WaitForNextPicture();
                return take();
            }
            finally
            {
                windows.ForEach(window => NativeMethods.SetLeftOutOfPictures(window, !_showInScreenshots));
                Interlocked.Exchange(ref _shownSince, Stopwatch.GetTimestamp());
            }
        }
    }

    /// <summary>Moves the window to a place given in physical pixels.</summary>
    public void Place(PixelRect bounds) => NativeMethods.Place(_handle, bounds.Round());

    /// <summary>
    /// Shows the window again after <see cref="Window.Hide"/>. Windows can forget meanwhile that it is to be left out of
    /// pictures.
    /// </summary>
    public void Reappear()
    {
        lock (Taking)
        {
            Show();
            NativeMethods.SetLeftOutOfPictures(_handle, !_showInScreenshots);
        }
    }

    /// <summary>
    /// Shows exactly these words. Everything changes in one step, and what is shown already is not even drawn again.
    /// </summary>
    /// <returns>How many words were added, moved or removed.</returns>
    public int ShowWords(IReadOnlyList<ShownWord> words) => _view.Show(words);

    /// <summary>
    /// Hides everything drawn, or shows it again, without closing the window. Whatever <see cref="ShowWords"/> gets meanwhile
    /// appears in the same step.
    /// </summary>
    public void SetHidden(bool isHidden) => _view.SetHidden(isHidden);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        NativeMethods.MakeClickThrough(_handle);
        HwndSource.FromHwnd(_handle).AddHook(OnMessage);
        _view.SetScale(VisualTreeHelper.GetDpi(this).DpiScaleX);
        lock (Taking)
        {
            CanBeLeftOut = NativeMethods.SetLeftOutOfPictures(_handle, true);
            if (_showInScreenshots)
            {
                NativeMethods.SetLeftOutOfPictures(_handle, false);
            }

            Open[_handle] = true;
        }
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

    /// <summary>
    /// One visual per word. A word that moves only gets another offset, so scrolling draws nothing anew. Places are in
    /// physical pixels from the corner of the window.
    /// </summary>
    private sealed class WordsView : FrameworkElement
    {
        private readonly ContainerVisual _root = new();
        private readonly Dictionary<WordDrawing, DrawingVisual> _visuals = new(ReferenceEqualityComparer.Instance);

        public WordsView()
        {
            IsHitTestVisible = false;
            ClipToBounds = true;
            RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);

            // Transparent windows fall back to grey text; behind every word there is a solid mask, so this is safe.
            RenderOptions.SetClearTypeHint(this, ClearTypeHint.Enabled);

            // Otherwise WPF draws text that moves less exactly, and a word that was moved looks different from a new one.
            TextOptions.SetTextHintingMode(this, TextHintingMode.Fixed);
            AddVisualChild(_root);
        }

        protected override int VisualChildrenCount => 1;

        public void SetScale(double scale) => _root.Transform = new ScaleTransform(1 / scale, 1 / scale);

        public void SetHidden(bool isHidden) => _root.Opacity = isHidden ? 0 : 1;

        public int Show(IReadOnlyList<ShownWord> words)
        {
            var changes = 0;
            var gone = new Dictionary<WordDrawing, DrawingVisual>(_visuals, ReferenceEqualityComparer.Instance);
            foreach (var word in words)
            {
                var offset = new Vector(word.X, word.Y);
                if (!gone.Remove(word.Drawing) || !_visuals.TryGetValue(word.Drawing, out var visual))
                {
                    if (_visuals.ContainsKey(word.Drawing) || PageRenderer.Find(word.Drawing) is not { } drawing)
                    {
                        continue;
                    }

                    visual = new DrawingVisual();
                    using (var context = visual.RenderOpen())
                    {
                        context.DrawDrawing(drawing);
                    }

                    visual.Offset = offset;
                    _visuals[word.Drawing] = visual;
                    _root.Children.Add(visual);
                    changes++;
                }
                else if (visual.Offset != offset)
                {
                    visual.Offset = offset;
                    changes++;
                }
            }

            foreach (var (drawing, visual) in gone)
            {
                _root.Children.Remove(visual);
                _visuals.Remove(drawing);
                changes++;
            }

            return changes;
        }

        protected override Visual GetVisualChild(int index) => _root;
    }
}
