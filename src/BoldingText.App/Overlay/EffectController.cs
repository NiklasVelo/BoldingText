using System.Windows.Threading;
using BoldingText.App.Interop;
using BoldingText.Core.Geometry;
using BoldingText.Core.Regions;
using BoldingText.Core.Settings;
using BoldingText.Core.Targets;

namespace BoldingText.App.Overlay;

/// <summary>
/// Switches the emphasis in other programs on and off, and moves it on to the window in front. One window at a time.
/// Lives on the UI thread.
/// </summary>
internal sealed class EffectController : IDisposable
{
    /// <summary>While switching between windows, others come to the front for a moment.</summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(200);

    private readonly ForegroundWatcher _watcher;
    private readonly DispatcherTimer _settled;
    private AppSettings _settings;
    private PageOverlay? _overlay;

    private RegionSelector? _selector;

    /// <summary>The only part of the screen with emphasis, or null. Not kept when the app ends.</summary>
    private PixelRect? _region;

    /// <summary>The window of another program that was in front last, for switching on from the menu.</summary>
    private nint _lastUsable;

    public EffectController(AppSettings settings)
    {
        _settings = settings;
        _settled = new DispatcherTimer { Interval = SettleTime };
        _settled.Tick += (_, _) => MoveToFrontWindow();
        _watcher = new ForegroundWatcher(OnFrontChanged);
        OnFrontChanged();
        Status = PageOverlayMessages.For(PageOverlayStatus.Off, settings.Shortcut);
    }

    /// <summary><see cref="IsEnabled"/>, <see cref="Status"/> or <see cref="Details"/> has changed.</summary>
    public event EventHandler? Changed;

    /// <summary>The sample window while it is open; the shortcut switches its own overlay.</summary>
    public (nint Handle, Action Toggle)? SampleWindow { get; set; }

    public bool IsEnabled { get; private set; }

    public string Status { get; private set; }

    /// <summary>Numbers about the last capture, for finding problems. Holds no text from the screen.</summary>
    public string Details { get; private set; } = string.Empty;

    public bool HasRegion => _region is not null;

    /// <summary>What the shortcut for an area does: draw one, stop drawing, or lift it.</summary>
    public void ToggleRegion()
    {
        NoticeWindow.CloseCurrent();
        switch (RegionDecision.Decide(_selector is not null, HasRegion))
        {
            case RegionAction.Cancel:
                _selector?.Cancel();
                break;

            case RegionAction.Lift:
                SetRegion(null);
                if (!IsEnabled)
                {
                    // Otherwise nothing would show that the shortcut has done something.
                    NoticeWindow.Show("The selected area is lifted.", null);
                }

                break;

            default:
                SelectRegion();
                break;
        }
    }

    /// <summary>What the keyboard shortcut does.</summary>
    public void Toggle()
    {
        _selector?.Cancel();

        // An earlier message is about something else now, and it would cover the text.
        NoticeWindow.CloseCurrent();

        var front = NativeMethods.DescribeFront();
        var isSample = SampleWindow?.Handle == front.Handle;
        var action = ToggleDecision.Decide(
            front.Handle, front.IsShell || (front.IsOwn && !isSample), SampleWindow?.Handle ?? 0, _overlay?.Window ?? 0);
        switch (action)
        {
            case ToggleAction.ToggleOwnWindow:
                SampleWindow?.Toggle();
                break;

            case ToggleAction.Start:
                IsEnabled = true;
                Start(front.Handle, isExplicit: true);
                break;

            case ToggleAction.Stop:
                SetEnabled(false);
                break;

            default:
                if (IsEnabled)
                {
                    SetEnabled(false);
                }
                else
                {
                    Report(PageOverlayStatus.NoWindow);
                    NoticeWindow.Show(Status, null);
                }

                break;
        }
    }

    /// <summary>What the menu and the settings do: begins with the last window, or waits for the next one.</summary>
    public void SetEnabled(bool enabled)
    {
        NoticeWindow.CloseCurrent();
        IsEnabled = enabled;
        Stop();
        if (!enabled)
        {
            Report(PageOverlayStatus.Off);
        }
        else if (_lastUsable != 0 && NativeMethods.IsWindow(_lastUsable) && NativeMethods.IsShown(_lastUsable))
        {
            Start(_lastUsable, isExplicit: false);
        }
        else
        {
            Report(PageOverlayStatus.Waiting);
        }
    }

    public void Configure(AppSettings settings)
    {
        _settings = settings;
        _overlay?.Configure(settings);
        if (!IsEnabled)
        {
            // The text names the shortcut.
            Report(PageOverlayStatus.Off);
        }
    }

    public void Dispose()
    {
        _selector?.Cancel();
        _settled.Stop();
        _watcher.Dispose();
        Stop();
        NoticeWindow.CloseCurrent();
    }

    private void SelectRegion()
    {
        var front = NativeMethods.DescribeFront();
        var window = front.IsUsable ? front.Handle : _lastUsable;
        _selector = new RegionSelector();
        _selector.Finished += region =>
        {
            _selector = null;

            // The window the user came from; it would not always come to the front by itself. If they have gone to
            // another one, they stay there.
            if (NativeMethods.DescribeFront() is { Handle: 0 } or { IsOwn: true })
            {
                NativeMethods.SetForegroundWindow(front.Handle);
            }

            if (region is not null)
            {
                SetRegion(region);
                StartInRegion(window);
            }
        };
        _selector.Show();
        _selector.Activate();
    }

    private void SetRegion(PixelRect? region)
    {
        _region = region;
        _overlay?.SetRegion(region);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Whoever chooses an area wants to see the emphasis there.</summary>
    private async void StartInRegion(nint window)
    {
        if (IsEnabled && _overlay is not null)
        {
            return;
        }

        // The dimmed screen must be gone before a picture is taken.
        await Task.Delay(100);
        if (_region is null || _overlay is not null)
        {
            return;
        }

        IsEnabled = true;
        if (window != 0 && NativeMethods.IsWindow(window) && NativeMethods.IsShown(window))
        {
            Start(window, isExplicit: true);
        }
        else
        {
            Report(PageOverlayStatus.Waiting);
        }
    }

    private void OnFrontChanged()
    {
        var front = NativeMethods.DescribeFront();
        if (front.IsUsable)
        {
            _lastUsable = front.Handle;
        }

        // Starts again with every change.
        _settled.Stop();
        _settled.Start();
    }

    private void MoveToFrontWindow()
    {
        _settled.Stop();
        var front = NativeMethods.DescribeFront();
        if (FollowDecision.ShouldMoveTo(IsEnabled, front, _overlay?.Window ?? 0))
        {
            Start(front.Handle, isExplicit: false);
        }
    }

    private void Start(nint window, bool isExplicit)
    {
        Stop();
        _overlay = new PageOverlay(window, _settings, _region, isExplicit);
        _overlay.StatusChanged += OnStatusChanged;
        _overlay.Ended += OnEnded;
        Report(PageOverlayStatus.Searching);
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
            // It could not be switched on where the user wanted it.
            IsEnabled = false;
            Changed?.Invoke(this, EventArgs.Empty);
            NoticeWindow.Show(Status, bounds);
        }
        else
        {
            // The window behind may have come to the front before this one was gone.
            OnFrontChanged();
        }
    }

    private void Report(PageOverlayStatus status)
    {
        Status = PageOverlayMessages.For(status, _settings.Shortcut);
        Details = _overlay?.Diagnosis ?? string.Empty;
        if (_overlay?.Report is { } report && status is PageOverlayStatus.Active or PageOverlayStatus.NothingMatched)
        {
            Status += $" {report.Shown} of {report.Total} words."
                + (HasRegion ? $" Only in the selected area; {_settings.RegionShortcut} lifts it." : string.Empty);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
