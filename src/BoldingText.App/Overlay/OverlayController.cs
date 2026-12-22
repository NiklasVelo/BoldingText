using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Threading;
using BoldingText.App.Automation;
using BoldingText.App.Interop;
using BoldingText.Core.Capture;
using BoldingText.Core.Formatting;
using BoldingText.Core.Geometry;
using BoldingText.Core.Layout;
using BoldingText.Core.Tracking;
using UiAutomation = System.Windows.Automation.Automation;

namespace BoldingText.App.Overlay;

internal enum OverlayStatus
{
    Off,
    Active,
    NothingToShow,
    PasswordField,
}

/// <summary>
/// Connects one text element with its overlay. Lives on the UI thread; UI Automation is used on worker threads,
/// one request at a time.
/// </summary>
internal sealed class OverlayController : IDisposable
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(15);
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(50);

    /// <summary>Not every change raises an event, so the state is also compared regularly.</summary>
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMilliseconds(75);

    private readonly nint _targetWindow;
    private readonly string _automationId;
    private readonly OverlayWindow _overlay;
    private readonly WindowLocationWatcher _watcher;
    private readonly DispatcherTimer _timer;
    private readonly RefreshScheduler _scheduler = new(QuietPeriod);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly CancellationTokenSource _closing = new();

    private EmphasisOptions _options;
    private OverlayStyle _style;
    private UiaTextTarget? _target;
    private TargetState? _lastState;
    private PixelRect? _lastWindowBounds;
    private PixelRect? _sceneBounds;
    private TimeSpan _nextCheck;
    private bool _busy;

    /// <param name="targetWindow">A window that is already shown.</param>
    /// <param name="automationId">Identifies the text element inside the window.</param>
    /// <param name="options">How much to emphasise.</param>
    /// <param name="style">Look of the original text.</param>
    public OverlayController(Window targetWindow, string automationId, EmphasisOptions options, OverlayStyle style)
    {
        _targetWindow = new WindowInteropHelper(targetWindow).Handle;
        _automationId = automationId;
        _options = options;
        _style = style;

        _overlay = new OverlayWindow(targetWindow);
        _overlay.Show();
        _overlay.DpiChanged += (_, _) => Notify(TargetChange.Invalidated);

        _lastWindowBounds = NativeMethods.GetBounds(_targetWindow);
        _watcher = new WindowLocationWatcher(_targetWindow, OnWindowLocationChanged);
        _timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TickInterval };
        _timer.Tick += OnTick;
    }

    public event EventHandler? StatusChanged;

    public OverlayStatus Status
    {
        get;
        private set
        {
            if (field != value)
            {
                field = value;
                StatusChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public bool IsEnabled => _scheduler.IsEnabled;

    public void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            _scheduler.Enable(_clock.Elapsed);
            _timer.Start();
        }
        else
        {
            _timer.Stop();
            _scheduler.Disable();
            _lastState = null;
            ClearOverlay();
            Status = OverlayStatus.Off;
        }
    }

    public void Configure(EmphasisOptions options, OverlayStyle style)
    {
        _options = options;
        _style = style;
        Notify(TargetChange.Invalidated);
    }

    public void Dispose()
    {
        SetEnabled(false);
        _closing.Cancel();
        _watcher.Dispose();
        _overlay.Close();

        if (_target is { } target)
        {
            // Must not happen on the UI thread, see UiaTextTarget.
            Task.Run(() => RunGuarded(() =>
            {
                UiAutomation.RemoveAutomationEventHandler(TextPattern.TextChangedEvent, target.Element, OnTextChanged);
                UiAutomation.RemoveAutomationPropertyChangedEventHandler(target.Element, OnScrolled);
                return true;
            }));
        }
    }

    /// <summary>Runs a request; the default value if the element went away or did not answer.</summary>
    private static T? RunGuarded<T>(Func<T> request)
    {
        try
        {
            return request();
        }
        catch (Exception e) when (e is ElementNotAvailableException
            or InvalidOperationException
            or ArgumentException
            or COMException
            or TimeoutException)
        {
            // Deliberately not logged: messages could contain text from the screen.
            return default;
        }
    }

    private async void OnTick(object? sender, EventArgs e)
    {
        if (_busy || NativeMethods.IsIconic(_targetWindow))
        {
            return;
        }

        _busy = true;
        try
        {
            if (_scheduler.TryBegin(_clock.Elapsed, out var ticket))
            {
                await CaptureAsync(ticket);
            }
            else if (_clock.Elapsed >= _nextCheck)
            {
                await CheckAsync();
                _nextCheck = _clock.Elapsed + CheckInterval;
            }
        }
        catch (OperationCanceledException)
        {
            // The window is closing.
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task CaptureAsync(long ticket)
    {
        var options = _options;
        var token = _closing.Token;
        var result = await Task.Run(
            () => RunGuarded(() => FindTarget() is { } target ? TextCapture.Capture(target, options, token) : null),
            token);

        // Without a state, the next check counts as a change and leads to another attempt.
        _lastState = result?.Snapshot?.State;

        var succeeded = result?.Status == CaptureStatus.Success;
        if (_scheduler.Complete(ticket, succeeded, result?.Status == CaptureStatus.Unstable, _clock.Elapsed))
        {
            Show(result!.Snapshot!);
            Status = OverlayStatus.Active;
        }
        else if (!_scheduler.IsContentValid)
        {
            ClearOverlay();
            if (_scheduler.IsEnabled && result?.Status is CaptureStatus.Refused or CaptureStatus.Empty or null)
            {
                Status = result?.Status == CaptureStatus.Refused
                    ? OverlayStatus.PasswordField
                    : OverlayStatus.NothingToShow;
            }
        }
    }

    private async Task CheckAsync()
    {
        var state = await Task.Run(
            () => RunGuarded(() => _target is { } target ? TextCapture.ReadState(target) : null),
            _closing.Token);

        if (state is null)
        {
            // Gone, or a password field now: drop what is shown.
            if (_lastState is not null)
            {
                _lastState = null;
                Notify(TargetChange.Invalidated);
            }

            return;
        }

        if (_lastState is null)
        {
            if (state.Visible is not null)
            {
                Notify(TargetChange.Invalidated);
            }

            return;
        }

        var change = ChangeDetector.Compare(_lastState, state);
        if (change == TargetChange.Moved && _sceneBounds is not null)
        {
            MoveOverlay(state.Bounds);
        }

        Notify(change);
    }

    /// <summary>Looks up the element once and subscribes to its changes. Runs on a worker thread.</summary>
    private UiaTextTarget? FindTarget()
    {
        if (_target is not null)
        {
            return _target;
        }

        var element = AutomationElement.FromHandle(_targetWindow).FindFirst(
            TreeScope.Descendants,
            new PropertyCondition(AutomationElement.AutomationIdProperty, _automationId));
        if (element is null)
        {
            return null;
        }

        var target = new UiaTextTarget(element);
        if (TextCapture.MayRead(target))
        {
            UiAutomation.AddAutomationEventHandler(
                TextPattern.TextChangedEvent, element, TreeScope.Element, OnTextChanged);
            UiAutomation.AddAutomationPropertyChangedEventHandler(
                element, TreeScope.Element, OnScrolled, ScrollPattern.VerticalScrollPercentProperty);
        }

        return _target = target;
    }

    private void OnTextChanged(object sender, AutomationEventArgs e) => NotifyFromWorker();

    private void OnScrolled(object sender, AutomationPropertyChangedEventArgs e) => NotifyFromWorker();

    private void NotifyFromWorker() =>
        _overlay.Dispatcher.BeginInvoke(DispatcherPriority.Send, () => Notify(TargetChange.Invalidated));

    private void OnWindowLocationChanged()
    {
        var bounds = NativeMethods.GetBounds(_targetWindow);
        if (bounds is { } after && _lastWindowBounds is { } before)
        {
            var change = ChangeDetector.Compare(before, after);
            if (change == TargetChange.Moved && _sceneBounds is { } scene)
            {
                MoveOverlay(scene.Offset(after.Left - before.Left, after.Top - before.Top));
            }

            Notify(change);
        }

        _lastWindowBounds = bounds;
    }

    private void Notify(TargetChange change)
    {
        _scheduler.Notify(change, _clock.Elapsed);
        if (!_scheduler.IsContentValid)
        {
            ClearOverlay();
        }
    }

    private void Show(TextSnapshot snapshot)
    {
        // Move first: this can change the monitor and with it the scale used for the layout.
        MoveOverlay(snapshot.State.Bounds);
        var scale = _overlay.Scale;
        var renderer = new WordRenderer(_style, scale);
        var scene = OverlayLayout.Arrange(
            snapshot, _style.FontSize, NativeMethods.GetScale(_targetWindow), scale, renderer);
        _overlay.ShowScene(scene, renderer);
    }

    private void MoveOverlay(PixelRect bounds)
    {
        _sceneBounds = bounds;
        _overlay.Place(bounds);
    }

    private void ClearOverlay()
    {
        _sceneBounds = null;
        _overlay.Clear();
    }
}
