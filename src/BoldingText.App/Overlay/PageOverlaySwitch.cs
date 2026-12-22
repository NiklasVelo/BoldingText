using System.Windows;
using BoldingText.App.Interop;
using BoldingText.Core.Formatting;
using BoldingText.Core.Targets;

namespace BoldingText.App.Overlay;

/// <summary>What the keyboard shortcut switches: the window in front, one at a time. Lives on the UI thread.</summary>
/// <param name="ownWindow">The test window.</param>
/// <param name="toggleOwnWindow">Called if the test window itself is in front.</param>
internal sealed class PageOverlaySwitch(nint ownWindow, Action toggleOwnWindow) : IDisposable
{
    private PageOverlay? _overlay;

    public event EventHandler? StatusChanged;

    public string Status { get; private set; } = PageOverlayMessages.For(PageOverlayStatus.Off);

    /// <summary>Numbers about the last capture, for finding problems. Holds no text from the screen.</summary>
    public string Details { get; private set; } = string.Empty;

    public void Toggle(EmphasisOptions options, FontWeight weight)
    {
        // An earlier message is about something else now, and it would cover the text.
        NoticeWindow.CloseCurrent();

        var active = NativeMethods.GetForegroundWindow();
        switch (ToggleDecision.Decide(active, NativeMethods.IsShell(active), ownWindow, _overlay?.Window ?? 0))
        {
            case ToggleAction.ToggleOwnWindow:
                toggleOwnWindow();
                break;

            case ToggleAction.Start:
                Stop();
                _overlay = new PageOverlay(active, options, weight);
                _overlay.StatusChanged += OnStatusChanged;
                _overlay.Ended += OnEnded;
                Report(PageOverlayStatus.Searching);
                break;

            case ToggleAction.Stop:
                Stop();
                Report(PageOverlayStatus.Off);
                break;

            default:
                Report(PageOverlayStatus.NoWindow);
                NoticeWindow.Show(Status, null);
                break;
        }
    }

    public void Configure(EmphasisOptions options, FontWeight weight) => _overlay?.Configure(options, weight);

    public void Dispose()
    {
        Stop();
        NoticeWindow.CloseCurrent();
    }

    private void Stop()
    {
        _overlay?.Dispose();
        _overlay = null;
    }

    private void OnStatusChanged(object? sender, EventArgs e)
    {
        if (sender is PageOverlay overlay && ReferenceEquals(overlay, _overlay))
        {
            Report(overlay.Status);
        }
    }

    private void OnEnded(object? sender, EventArgs e)
    {
        if (sender is not PageOverlay overlay || !ReferenceEquals(overlay, _overlay))
        {
            return;
        }

        var bounds = NativeMethods.GetBounds(overlay.Window);
        Stop();
        if (overlay.Status != PageOverlayStatus.WindowClosed)
        {
            NoticeWindow.Show(Status, bounds);
        }
    }

    private void Report(PageOverlayStatus status)
    {
        Status = PageOverlayMessages.For(status);
        Details = string.Empty;
        if (_overlay?.Report is { } report && status is PageOverlayStatus.Active or PageOverlayStatus.NothingMatched)
        {
            Status += $" {report.Shown} of {report.Total} words.";
            Details = FormattableString.Invariant(
                $"{_overlay.CaptureTime.TotalMilliseconds:0} ms; not emphasised: {(report.Shown == report.Total ? "none" : report)}");
        }

        StatusChanged?.Invoke(this, EventArgs.Empty);
    }
}
