using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace BoldingText.StartTest;

/// <summary>A small window of this program. For the app it is a foreign one.</summary>
internal sealed class OwnWindow : IDisposable
{
    private readonly Dispatcher _dispatcher;

    public OwnWindow(string title, Func<UIElement> createContent)
    {
        var opened = new TaskCompletionSource<(nint, Dispatcher)>();
        var thread = new Thread(() =>
        {
            var window = new Window
            {
                Title = title,
                Width = 480,
                Height = 240,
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

    public void Dispose() => _dispatcher.InvokeShutdown();
}
