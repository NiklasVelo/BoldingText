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
    private readonly Dispatcher _dispatcher;

    public OwnWindow(string title, Func<UIElement> createContent, int width = 480, int height = 240)
    {
        var opened = new TaskCompletionSource<(nint, Dispatcher)>();
        var thread = new Thread(() =>
        {
            var window = new Window
            {
                Title = title,
                Width = width,
                Height = height,
                Left = 100,
                Top = 100,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Content = new StackPanel { Margin = new Thickness(24), Children = { createContent() } },
            };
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

/// <summary>Draws text without telling anybody about it, as games and remote desktops do.</summary>
internal sealed class SilentText : FrameworkElement
{
    protected override Size MeasureOverride(Size availableSize) => new(400, 120);

    protected override void OnRender(DrawingContext drawingContext) => drawingContext.DrawText(
        new FormattedText(
            TestPage.ShortText,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface("Segoe UI"),
            16,
            Brushes.Black,
            VisualTreeHelper.GetDpi(this).PixelsPerDip),
        new Point(0, 0));
}
