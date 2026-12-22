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

    /// <summary>
    /// The only part of its window with emphasis, or null. Other windows are emphasised as a whole. Not kept when the app
    /// ends.
    /// </summary>
    private WindowRegion? _region;

    /// <summary>The windows for which the user has been told that passwords cannot be recognised in them.</summary>
    private readonly HashSet<WindowId> _hinted = [];

    /// <summary>The window of another program that was in front last, for switching on from the menu.</summary>
    private nint _lastUsable;

    public EffectController(AppSettings settings)
    {
        _settings = settings;
        _settled = new DispatcherTimer { Interval = SettleTime };
        _settled.Tick += (_, _) => MoveToFrontWindow();
        _watcher = new ForegroundWatcher(OnFrontChanged);
        OnFrontChanged();
        Status = PageOverlayMessages.For(PageOverlayStatus.Off, settings);
    }

    /// <summary><see cref="IsEnabled"/>, <see cref="Status"/> or <see cref="Details"/> has changed.</summary>
    public event EventHandler? Changed;

    /// <summary>The sample window while it is open; the shortcut switches its own overlay.</summary>
    public (nint Handle, Action Toggle)? SampleWindow { get; set; }

    public bool IsEnabled { get; private set; }

    public string Status { get; private set; }

    /// <summary>Numbers about the last capture, for finding problems. Holds no text from the screen.</summary>
    public string Details { get; private set; } = string.Empty;

    /// <summary>Whether there is an area in the window the user works in.</summary>
    public bool HasRegion => _region is { } region && region.Window.Handle == FindWindowForRegion();

    /// <summary>What the shortcut for an area does: draw one, stop drawing, or lift it.</summary>
    public void ToggleRegion()
    {
        NoticeWindow.CloseCurrent();
        ForgetClosedWindows();
        switch (RegionDecision.Decide(_selector is not null, HasRegion))
        {
            case RegionAction.Cancel:
                _selector?.Cancel();
                break;

            case RegionAction.Lift:
                LiftRegion();
                if (_overlay is null)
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

    /// <summary>
    /// The window an area is drawn in: the emphasised one while the user is in it, in a dialog of it, or in the app itself.
    /// </summary>
    private nint FindWindowForRegion()
    {
        var front = NativeMethods.DescribeFront();
        return _overlay is { } overlay && !FollowDecision.ShouldMoveTo(isEnabled: true, front, overlay.Window) ? overlay.Window
            : front.IsUsable ? front.Handle
            : _lastUsable;
    }

    private void SelectRegion()
    {
        var front = NativeMethods.DescribeFront();
        var window = FindWindowForRegion();
        if (NativeMethods.GetId(window) is not { } id || !NativeMethods.IsShown(window))
        {
            NoticeWindow.Show(PageOverlayMessages.For(PageOverlayStatus.NoWindow, _settings), null);
            return;
        }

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

            if (region is { } bounds)
            {
                _region = new WindowRegion(id, bounds);
                StartInRegion(_region);
                Changed?.Invoke(this, EventArgs.Empty);
            }
        };
        _selector.Show();
        _selector.Activate();
    }

    private void LiftRegion()
    {
        if (_overlay is { } overlay && overlay.Window == _region?.Window.Handle)
        {
            overlay.SetRegion(null);
        }

        _region = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>An area is over with its window. A new window can get the same number.</summary>
    private void ForgetClosedWindows()
    {
        _hinted.RemoveWhere(id => NativeMethods.GetId(id.Handle) != id);
        if (_region is { } region && NativeMethods.GetId(region.Window.Handle) != region.Window)
        {
            _region = null;
        }
    }

    /// <summary>Whoever chooses an area wants to see the emphasis there.</summary>
    private async void StartInRegion(WindowRegion region)
    {
        var window = region.Window.Handle;
        if (_overlay is { } overlay && overlay.Window == window)
        {
            overlay.SetRegion(region.Bounds);
            return;
        }

        // The dimmed screen must be gone before a picture is taken.
        await Task.Delay(100);
        if (!ReferenceEquals(region, _region) || _overlay?.Window == window)
        {
            // Lifted, or the emphasis has moved there by itself and has taken the area along.
            return;
        }

        if (NativeMethods.GetId(window) == region.Window && NativeMethods.IsShown(window))
        {
            IsEnabled = true;
            Start(window, isExplicit: true);
        }
    }

    private void OnFrontChanged()
    {
        var front = NativeMethods.DescribeFront();
        if (front.IsUsable)
        {
            _lastUsable = front.Handle;
        }

        if (_region is not null)
        {
            // The menu says whether the window in front has an area.
            ForgetClosedWindows();
            Changed?.Invoke(this, EventArgs.Empty);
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
        ForgetClosedWindows();
        var id = NativeMethods.GetId(window);
        _overlay = new PageOverlay(
            window, _settings, _region?.For(id), isExplicit, isHinted: id is { } known && _hinted.Contains(known));
        _overlay.Hinted += (_, _) =>
        {
            if (id is { } told)
            {
                _hinted.Add(told);
            }
        };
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
        Status = PageOverlayMessages.For(status, _settings);
        Details = _overlay?.Diagnosis ?? string.Empty;
        if (_overlay?.Report is { } report && status is PageOverlayStatus.Active or PageOverlayStatus.NothingMatched)
        {
            Status += $" {report.Shown} of {report.Total} words."
                + (_overlay.HasRegion ? $" Only in the selected area; {_settings.RegionShortcut} lifts it." : string.Empty);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
