using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace BoldingText.StartTest;

/// <summary>A small window of this program. For the app it is a foreign one.</summary>
internal sealed class OwnWindow : IDisposable
{
    public const string CommonTitle = "Window for the start test";

    private readonly Dispatcher _dispatcher;

    public OwnWindow(string title, Func<UIElement> createContent, int width = 480, int height = 240, int left = 100, int top = 100)
    {
        var opened = new TaskCompletionSource<(nint, Dispatcher)>();
        var thread = new Thread(() =>
        {
            var window = new Window
            {
                Title = title,
                Width = width,
                Height = height,
                Left = left,
                Top = top,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Content = new StackPanel { Margin = new Thickness(24), Children = { createContent() } },
            };

            // Otherwise Windows moves and fades it in for a while, and the first picture shows it on its way.
            window.SourceInitialized += (_, _) => NativeMethods.DisableTransitions(new WindowInteropHelper(window).Handle);
            window.ContentRendered += (_, _) =>
                opened.TrySetResult((new WindowInteropHelper(window).Handle, window.Dispatcher));
            window.Show();
            Dispatcher.Run();
        })
        {
            IsBackground = true,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!opened.Task.Wait(TimeSpan.FromSeconds(15)))
        {
            throw new StartTestException("The test could not open a window of its own.");
        }

        (Handle, _dispatcher) = opened.Task.Result;
    }

    public nint Handle { get; }

    /// <summary>Runs something on the thread of the window, such as changing its text.</summary>
    public void Invoke(Action action) => _dispatcher.Invoke(action);

    public void Dispose() => _dispatcher.InvokeShutdown();
}

/// <summary>
/// Draws everything itself and tells nobody about it, as games do. The background never rests. One text stands on a plain
/// panel, another directly on the moving picture.
/// </summary>
internal sealed class MovingPicture : FrameworkElement
{
    private const double Side = 40;
    private readonly string _onPanel;
    private readonly string _onPicture;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(30) };
    private int _frame;

    public MovingPicture(string onPanel, string onPicture)
    {
        (_onPanel, _onPicture) = (onPanel, onPicture);
        _timer.Tick += (_, _) =>
        {
            _frame++;
            InvalidateVisual();
        };
        _timer.Start();
    }

    /// <summary>The panel, relative to this element.</summary>
    public static Rect Panel { get; } = new(20, 20, 640, 130);

    /// <summary>The place of a part on the screen in physical pixels. Only for the thread of its window.</summary>
    public NativeMethods.NativeRect Locate(Rect part)
    {
        var (start, end) = (PointToScreen(part.TopLeft), PointToScreen(part.BottomRight));
        return new NativeMethods.NativeRect((int)start.X, (int)start.Y, (int)end.X, (int)end.Y);
    }

    protected override Size MeasureOverride(Size availableSize) => new(700, 400);

    protected override void OnRender(DrawingContext drawingContext)
    {
        // Coloured squares that drift and change their colours. None is as light as the text.
        drawingContext.PushClip(new RectangleGeometry(new Rect(RenderSize)));
        for (var row = 0; row * Side < ActualHeight; row++)
        {
            for (var column = -1; column * Side < ActualWidth; column++)
            {
                var hue = (row * 37) + (column * 61) + _frame;
                drawingContext.DrawRectangle(
                    new SolidColorBrush(Color.FromRgb((byte)(40 + (hue * 3 % 90)), (byte)(50 + (hue * 5 % 80)), (byte)(60 + (hue * 7 % 70)))),
                    null,
                    new Rect((column * Side) + (_frame * 2 % Side), row * Side, Side + 1, Side + 1));
            }
        }

        drawingContext.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x18, 0x20, 0x28)), null, Panel);
        drawingContext.DrawText(Format(_onPanel, 18, Panel.Width - 24), new Point(Panel.Left + 12, Panel.Top + 8));
        drawingContext.DrawText(Format(_onPicture, 26, 640), new Point(32, 190));
        drawingContext.Pop();
    }

    private FormattedText Format(string text, double size, double width) => new(
        text,
        CultureInfo.InvariantCulture,
        FlowDirection.LeftToRight,
        new Typeface("Segoe UI"),
        size,
        Brushes.White,
        VisualTreeHelper.GetDpi(this).PixelsPerDip)
    {
        MaxTextWidth = width,
    };
}
