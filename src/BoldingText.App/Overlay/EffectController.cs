using System.Windows.Threading;
using BoldingText.App.Automation;
using BoldingText.App.Interop;
using BoldingText.App.Recognition;
using BoldingText.Core.Settings;
using BoldingText.Core.Targets;
using BoldingText.Core.Tracking;

namespace BoldingText.App.Overlay;

/// <summary>
/// Switches the emphasis on and off for the whole computer. While it is on, every window that can be seen has an overlay of
/// its own; new windows get one by themselves. Lives on the UI thread.
/// </summary>
internal sealed class EffectController : IDisposable
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(15);

    /// <summary>While nobody uses the computer and nothing moves.</summary>
    private static readonly TimeSpan CalmTickInterval = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan CalmAfter = TimeSpan.FromSeconds(1.5);

    /// <summary>How often new windows are looked for. Another window in front is noticed at once.</summary>
    private static readonly TimeSpan ChooseInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>The other windows begin a little later, so that the one in front is done first.</summary>
    private static readonly TimeSpan OthersDelay = TimeSpan.FromMilliseconds(500);

    /// <summary>A window that comes back soon still has its words.</summary>
    private static readonly TimeSpan KeepTime = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan ReportInterval = TimeSpan.FromMilliseconds(200);

    private readonly Dictionary<nint, (PageOverlay Overlay, TimeSpan LastChosen)> _overlays = [];
    private readonly ForegroundWatcher _watcher;
    private readonly DispatcherTimer _timer;
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private AppSettings _settings;

    // They exist only while the emphasis is on.
    private AutomationWorker? _eye;
    private RecognitionService? _recognition;
    private ScrollInputWatcher? _input;
    private ScrollBarWatcher? _scrollBars;

    /// <summary>The windows at the last tick, so that not every step of the wheel asks for all of them.</summary>
    private IReadOnlyList<StackedWindow> _windows = [];

    /// <summary>The window the user works in; the last one while they are in the settings or the start menu.</summary>
    private nint _front;
    private TimeSpan _enabledAt;
    private TimeSpan _nextChoice;
    private TimeSpan _nextReport;
    private bool _hasNews;

    public EffectController(AppSettings settings)
    {
        _settings = settings;
        Status = EffectMessages.GetOff(settings);
        OverlayWindow.ShowInScreenshots(settings.ShowInScreenshots);
        _timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TickInterval };
        _timer.Tick += (_, _) => Tick();
        _watcher = new ForegroundWatcher(OnFrontChanged);
        OnFrontChanged();
    }

    /// <summary><see cref="IsEnabled"/>, <see cref="Status"/> or <see cref="Details"/> has changed.</summary>
    public event EventHandler? Changed;

    /// <summary>The window with the sample text while it is open. It is treated like one of another program.</summary>
    public nint SampleWindow { get; set; }

    public bool IsEnabled { get; private set; }

    public string Status { get; private set; }

    /// <summary>Numbers for finding problems, first about the window in front. Holds no text from the screen.</summary>
    public string Details { get; private set; } = string.Empty;

    /// <summary>What the keyboard shortcut does, wherever it is pressed.</summary>
    public void Toggle() => SetEnabled(!IsEnabled);

    public void SetEnabled(bool enabled)
    {
        if (enabled == IsEnabled)
        {
            return;
        }

        if (enabled && !OverlayWindow.IsSupported)
        {
            Report(EffectMessages.NotSupported);
            return;
        }

        IsEnabled = enabled;
        if (!enabled)
        {
            Stop();
            Report(EffectMessages.GetOff(_settings));
            return;
        }

        _eye = new AutomationWorker();
        _recognition = new RecognitionService();
        _input = new ScrollInputWatcher(OnScrollInput, OnTyping);
        _scrollBars = new ScrollBarWatcher(window => OnScrollInput(ScrollInput.ScrollBar, NativeMethods.GetTopLevel(window)));
        _enabledAt = _clock.Elapsed;
        _nextChoice = TimeSpan.Zero;
        _timer.Start();
        Report(EffectMessages.Searching);
        Tick();
    }

    public void Configure(AppSettings settings)
    {
        if (settings.ShowInScreenshots != _settings.ShowInScreenshots)
        {
            OverlayWindow.ShowInScreenshots(settings.ShowInScreenshots);
        }

        var isSameLook = (settings.Percent, settings.Weight) == (_settings.Percent, _settings.Weight);
        _settings = settings;
        if (!IsEnabled)
        {
            // The text names the shortcut.
            Report(EffectMessages.GetOff(settings));
        }
        else if (!isSameLook)
        {
            foreach (var (overlay, _) in _overlays.Values)
            {
                overlay.Configure(settings);
            }
        }
    }

    public void Dispose()
    {
        _watcher.Dispose();
        Stop();
    }

    private void Stop()
    {
        _timer.Stop();
        _input?.Dispose();
        _scrollBars?.Dispose();
        (_input, _scrollBars, _windows) = (null, null, []);
        foreach (var (overlay, _) in _overlays.Values)
        {
            overlay.Dispose();
        }

        _overlays.Clear();
        _eye?.Dispose();
        _recognition?.Dispose();
        (_eye, _recognition) = (null, null);
    }

    /// <summary>The wheel scrolls the window below the pointer, keys the one in front.</summary>
    private void OnScrollInput(ScrollInput input, (int X, int Y)? pointer) => OnScrollInput(
        input,
        pointer is { } place ? Stacking.FindAt(_windows, place.X, place.Y) : NativeMethods.GetForegroundWindow());

    private void OnScrollInput(ScrollInput input, nint window)
    {
        if (!_overlays.TryGetValue(window, out var entry))
        {
            return;
        }

        entry.Overlay.OnScrollInput(input);
        if (_timer.Interval != TickInterval)
        {
            _timer.Interval = TickInterval;
        }
    }

    private void OnTyping()
    {
        if (_overlays.TryGetValue(NativeMethods.GetForegroundWindow(), out var entry))
        {
            entry.Overlay.OnTyping();
        }
    }

    private void OnFrontChanged()
    {
        _nextChoice = TimeSpan.Zero;
        _hasNews = true;
        KeepOrder();
    }

    /// <summary>
    /// Another window has just come above others. Until the overlays are put in order, one could be seen on a window that is
    /// not its own, so this does not wait for the next tick.
    /// </summary>
    private void KeepOrder()
    {
        if (!IsEnabled || _overlays.Count == 0)
        {
            return;
        }

        var windows = NativeMethods.GetWindows();

        // Moving a window can lead to the next event.
        foreach (var (overlay, _) in _overlays.Values.ToList())
        {
            overlay.KeepOrder(windows);
        }
    }

    private void Tick()
    {
        if (!IsEnabled)
        {
            return;
        }

        var now = _clock.Elapsed;
        var windows = _windows = NativeMethods.GetWindows();
        if (now >= _nextChoice)
        {
            _nextChoice = now + ChooseInterval;
            Choose(windows, now);
            if (!IsEnabled)
            {
                return;
            }
        }

        var sinceInput = NativeMethods.GetTimeSinceInput();
        var isCalm = sinceInput >= CalmAfter;
        foreach (var (overlay, _) in _overlays.Values)
        {
            overlay.Tick(windows, overlay.Window == _front, sinceInput);
            isCalm &= overlay.Rest >= CalmAfter;
        }

        _timer.Interval = isCalm ? CalmTickInterval : TickInterval;
        if (_hasNews && now >= _nextReport)
        {
            _nextReport = now + ReportInterval;
            _hasNews = false;
            Report(DescribeState());
        }
    }

    private void Choose(IReadOnlyList<StackedWindow> windows, TimeSpan now)
    {
        var facts = windows.Select(window => NativeMethods.Describe(window, SampleWindow)).ToList();
        var inFront = NativeMethods.GetForegroundWindow();
        var chosen = WindowChooser.Choose(facts, inFront);
        if (chosen.Contains(inFront) && _front != inFront)
        {
            _front = inFront;
            _hasNews = true;
        }
        else if (!chosen.Contains(_front) && !facts.Exists(window => window.Window.Handle == _front))
        {
            _front = chosen.Count > 0 ? chosen[0] : 0;
            _hasNews = true;
        }

        foreach (var window in chosen)
        {
            if (_overlays.TryGetValue(window, out var known) && known.Overlay.IsAlive)
            {
                _overlays[window] = (known.Overlay, now);
            }
            else if (window == _front || now >= _enabledAt + OthersDelay)
            {
                known.Overlay?.Dispose();
                var overlay = new PageOverlay(window, _settings, _eye!, _recognition!);
                if (!overlay.IsSupported)
                {
                    overlay.Dispose();
                    SetEnabled(false);
                    Report(EffectMessages.NotSupported);
                    return;
                }

                overlay.Changed += (_, _) => _hasNews = true;
                overlay.OrderChanged += (_, _) => KeepOrder();
                _overlays[window] = (overlay, now);
            }
        }

        foreach (var (window, (overlay, lastChosen)) in _overlays.ToList())
        {
            if (!overlay.IsAlive || now - lastChosen > KeepTime)
            {
                overlay.Dispose();
                _overlays.Remove(window);
                _hasNews = true;
            }
        }
    }

    private string DescribeState()
    {
        if (!_overlays.TryGetValue(_front, out var entry))
        {
            return EffectMessages.NoWindow;
        }

        var front = entry.Overlay;
        return front.Shown > 0
            ? EffectMessages.GetWords(front.Shown, front.Total, _overlays.Values.Count(other => other.Overlay.Shown > 0))
            : !front.HasRead ? EffectMessages.Searching
            : front.NeedsRecognition && _recognition?.IsAvailable == false ? EffectMessages.NoLanguage
            : EffectMessages.NoText;
    }

    private void Report(string status)
    {
        Status = status;
        Details = string.Join("\n\n", _overlays.Values
            .Select(entry => entry.Overlay)
            .OrderBy(overlay => overlay.Window == _front ? 0 : 1)
            .Select((overlay, i) => i == 0
                ? overlay.Describe() + $"\nscroll input: {(_input?.IsWatching == true ? "watched" : "not watched")}"
                : $"other window: {NativeMethods.GetClass(overlay.Window)}, {overlay.Shown} of {overlay.Total} words"));
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
