using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using BoldingText.App.Interop;
using BoldingText.Core;

namespace BoldingText.App;

/// <summary>A short message above everything else that disappears by itself and never takes the focus.</summary>
internal sealed class NoticeWindow : Window
{
    private const double DistanceFromTop = 48;
    private static readonly TimeSpan Duration = TimeSpan.FromSeconds(5);
    private static NoticeWindow? _current;

    private readonly TextBlock _text;
    private readonly DispatcherTimer _timer;

    private NoticeWindow(string message)
    {
        _timer = new DispatcherTimer { Interval = Duration };
        Title = ProductInfo.DisplayName;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        AutomationProperties.SetAutomationId(this, "Notice");

        _text = new TextBlock
        {
            Text = message,
            MaxWidth = 420,
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brushes.White,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 14,
        };
        AutomationProperties.SetAutomationId(_text, "NoticeText");
        AutomationProperties.SetLiveSetting(_text, AutomationLiveSetting.Polite);
        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20)),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(16, 10, 16, 10),
            Child = _text,
        };
        _timer.Tick += (_, _) => Close();
    }

    /// <param name="message">The message. Must not contain text from the screen.</param>
    public static void Show(string message)
    {
        CloseCurrent();
        var notice = new NoticeWindow(message);
        _current = notice;
        notice.Show();

        var handle = new WindowInteropHelper(notice).Handle;
        if (NativeMethods.GetBounds(handle) is { } size)
        {
            var scale = VisualTreeHelper.GetDpi(notice).DpiScaleX;
            NativeMethods.MoveTo(
                handle, ((SystemParameters.PrimaryScreenWidth * scale) - size.Width) / 2, DistanceFromTop * scale);
        }

        // For people who use a screen reader.
        UIElementAutomationPeer.CreatePeerForElement(notice._text)?
            .RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        notice._timer.Start();
    }

    public static void CloseCurrent() => _current?.Close();

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        NativeMethods.MakeClickThrough(new WindowInteropHelper(this).Handle);
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        if (ReferenceEquals(_current, this))
        {
            _current = null;
        }

        base.OnClosed(e);
    }
}
