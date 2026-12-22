using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using BoldingText.App.Interop;
using BoldingText.Core;
using BoldingText.Core.Geometry;

namespace BoldingText.App;

/// <summary>A short message above everything else that disappears by itself and never takes the focus.</summary>
internal sealed class NoticeWindow : Window
{
    private const double DistanceFromTop = 48;
    private static readonly TimeSpan Duration = TimeSpan.FromSeconds(5);
    private static NoticeWindow? _current;

    private readonly TextBlock _text;
    private readonly DispatcherTimer _timer;

    private NoticeWindow(string message, TimeSpan duration, Action? read)
    {
        _timer = new DispatcherTimer { Interval = duration };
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
        _timer.Tick += (_, _) =>
        {
            Close();
            read?.Invoke();
        };
    }

    /// <summary>Whether it can still be seen.</summary>
    public bool IsOpen => ReferenceEquals(_current, this);

    /// <param name="message">The message. Must not contain text from the screen.</param>
    /// <param name="near">The window it is about, in physical pixels; the primary monitor if null.</param>
    /// <param name="duration">How long it stays; by default long enough for a sentence.</param>
    /// <param name="read">
    /// Called when it has been there for all of that time and has gone. Not called if it was closed before.
    /// </param>
    public static NoticeWindow Show(string message, PixelRect? near, TimeSpan? duration = null, Action? read = null)
    {
        CloseCurrent();
        var notice = new NoticeWindow(message, duration ?? Duration, read);
        _current = notice;
        notice.Show();

        var handle = new WindowInteropHelper(notice).Handle;
        if (NativeMethods.GetBounds(handle) is { } size)
        {
            var scale = VisualTreeHelper.GetDpi(notice).DpiScaleX;
            var area = near ?? new PixelRect(0, 0, SystemParameters.PrimaryScreenWidth * scale, 0);
            NativeMethods.MoveTo(
                handle, area.Left + ((area.Width - size.Width) / 2), area.Top + (DistanceFromTop * scale));
        }

        // For people who use a screen reader.
        UIElementAutomationPeer.CreatePeerForElement(notice._text)?
            .RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        notice._timer.Start();
        return notice;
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
