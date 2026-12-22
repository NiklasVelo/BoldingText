using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using BoldingText.App.Interop;
using BoldingText.Core.Geometry;
using BoldingText.Core.Regions;

namespace BoldingText.App;

/// <summary>Lies over all monitors while the user draws an area with the mouse. Takes no picture of the screen.</summary>
internal sealed class RegionSelector : Window
{
    private readonly Canvas _canvas = new();
    private readonly Rectangle _frame = new()
    {
        Stroke = Brushes.White,
        StrokeThickness = 2,
        Fill = new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF)),
        Visibility = Visibility.Collapsed,
    };

    private readonly PixelRect _screen = NativeMethods.GetVirtualScreen();
    private nint _handle;
    private (double X, double Y)? _start;
    private PixelRect? _selected;
    private bool _isClosing;

    public RegionSelector()
    {
        Title = "Choose an area";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;

        // Not fully transparent, or clicks would go through.
        Background = new SolidColorBrush(Color.FromArgb(0x60, 0, 0, 0));
        ShowInTaskbar = false;
        Topmost = true;
        Cursor = Cursors.Cross;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = 1;
        Height = 1;
        AutomationProperties.SetAutomationId(this, "RegionSelector");
        _canvas.Children.Add(_frame);
        Content = _canvas;
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Fill);
        Deactivated += (_, _) => Cancel();
    }

    /// <summary>Tells the chosen area in physical pixels, or null if the user changed their mind.</summary>
    public event Action<PixelRect?>? Finished;

    public void Cancel() => Finish(null);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        Fill();
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);

        // On the monitor with the mouse, near its place: the middle of all monitors can lie between two of them.
        var (x, y) = NativeMethods.GetPointer();
        var hint = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20)),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(16, 10, 16, 10),
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = "Draw an area with the mouse. Esc cancels.",
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 14,
            },
        };
        var place = ToCanvas(new PixelRect(x, y, 1, 1));
        Canvas.SetLeft(hint, Math.Max(0, Math.Min(place.Left + 16, ActualWidth - 340)));
        Canvas.SetTop(hint, Math.Max(0, Math.Min(place.Top + 16, ActualHeight - 60)));
        _canvas.Children.Add(hint);
        Activate();
        Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape)
        {
            Cancel();
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);

        // In physical pixels directly from Windows: this window can lie on monitors with different scaling.
        _start = NativeMethods.GetPointer();
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_start is { } start)
        {
            var (x, y) = NativeMethods.GetPointer();
            var place = ToCanvas(new PixelRect(
                Math.Min(start.X, x), Math.Min(start.Y, y), Math.Abs(x - start.X), Math.Abs(y - start.Y)));
            _frame.Visibility = Visibility.Visible;
            (_frame.Width, _frame.Height) = (place.Width, place.Height);
            Canvas.SetLeft(_frame, place.Left);
            Canvas.SetTop(_frame, place.Top);
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_start is { } start)
        {
            var (x, y) = NativeMethods.GetPointer();
            Finish(ScreenRegion.FromDrag(start.X, start.Y, x, y));
        }
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        Cancel();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _isClosing = true;
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        Finished?.Invoke(_selected);
    }

    private void Finish(PixelRect? selected)
    {
        if (!_isClosing)
        {
            _isClosing = true;
            _selected = selected;
            Close();
        }
    }

    private void Fill()
    {
        if (!_isClosing)
        {
            NativeMethods.Place(_handle, _screen);
        }
    }

    private PixelRect ToCanvas(PixelRect screen) =>
        new OverlayTransform(_screen, VisualTreeHelper.GetDpi(this).DpiScaleX).ToOverlay(screen);
}
