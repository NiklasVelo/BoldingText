using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Threading;
using BoldingText.App.Automation;
using BoldingText.App.Interop;
using BoldingText.App.Recognition;
using BoldingText.Core.Capture;
using BoldingText.Core.Geometry;
using BoldingText.Core.Layout;
using BoldingText.Core.Recognition;
using BoldingText.Core.Settings;
using BoldingText.Core.Tracking;
using UiAutomation = System.Windows.Automation.Automation;

namespace BoldingText.App.Overlay;

/// <summary>
/// Emphasises the text in a window of another program until it is disposed or the window closes. Lives on the UI thread;
/// everything that waits for the other program runs on a worker, one request at a time.
/// </summary>
internal sealed class PageOverlay : IDisposable
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(15);
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(50);

    /// <summary>Not every change raises an event. The quick check asks only whether something moved.</summary>
    private static readonly TimeSpan MarkInterval = TimeSpan.FromMilliseconds(75);

    /// <summary>The same while nobody uses the computer and nothing changes.</summary>
    private static readonly TimeSpan CalmMarkInterval = TimeSpan.FromMilliseconds(400);

    private static readonly TimeSpan CalmTickInterval = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan CalmAfter = TimeSpan.FromSeconds(1.5);

    /// <summary>The text check compares the emphasised lines with what stands there now.</summary>
    private static readonly TimeSpan TextInterval = TimeSpan.FromMilliseconds(600);

    /// <summary>
    /// The full check also finds text that was added elsewhere. It is the only one for programs that cannot read single
    /// lines again, and then takes the place of the text check.
    /// </summary>
    private static readonly TimeSpan FullInterval = TimeSpan.FromSeconds(3);

    private static readonly TimeSpan CalmFullInterval = TimeSpan.FromSeconds(10);

    /// <summary>After typing or loading, the emphasis returns when nothing has changed for this long.</summary>
    private static readonly TimeSpan ContentQuietPeriod = TimeSpan.FromMilliseconds(300);

    /// <summary>Longest time for reading, checked between requests.</summary>
    private static readonly TimeSpan ReadLimit = TimeSpan.FromSeconds(2);

    /// <summary>After this time without an answer, the overlay disappears: nobody knows whether it still fits.</summary>
    private static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(3);

    /// <summary>Browsers prepare their pages only when the first program asks, which takes a moment.</summary>
    private static readonly TimeSpan SearchLimit = TimeSpan.FromSeconds(6);

    /// <summary>Reading a window with too much text would keep its program busy if it was tried often.</summary>
    private static readonly TimeSpan SlowRetryInterval = TimeSpan.FromSeconds(20);

    private static readonly TimeSpan FieldDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan SearchInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(2);

    /// <summary>Looks for changes after text recognition. Compares pictures, which costs more than asking for places.</summary>
    private static readonly TimeSpan PictureInterval = TimeSpan.FromMilliseconds(200);

    private static readonly TimeSpan CalmPictureInterval = TimeSpan.FromSeconds(1);

    /// <summary>For changes away from the emphasised text: recognising again makes the emphasis blink.</summary>
    private static readonly TimeSpan RecognitionInterval = TimeSpan.FromSeconds(5);

    /// <summary>Longest time for recognising text, in addition to <see cref="ReadLimit"/>.</summary>
    private static readonly TimeSpan RecognitionLimit = TimeSpan.FromSeconds(4);

    /// <summary>Long enough to read the hint and to lift the area again. Nothing is recognised before it is over.</summary>
    private static readonly TimeSpan HintTime = TimeSpan.FromSeconds(9);

    /// <summary>Windows that come back are animated; before that ends, their text is not where it belongs.</summary>
    private static readonly TimeSpan AppearTime = TimeSpan.FromMilliseconds(400);

    private readonly OverlayWindow _overlay = new();
    private readonly AutomationWorker _worker = new();
    private readonly WindowLocationWatcher _watcher;
    private readonly ContentEventWatcher _contentWatcher;
    private readonly Attention _attention = new(CalmAfter);
    private readonly DispatcherTimer _timer;
    private readonly RefreshScheduler _scheduler = new(QuietPeriod);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly CancellationTokenSource _closing = new();
    private readonly uint _process;

    private readonly bool _isExplicit;
    private readonly string _class;
    private AppSettings _settings;
    private PixelRect? _region;

    /// <summary>Whether the user knows that passwords cannot be recognised in this window.</summary>
    private bool _isHinted;

    private NoticeWindow? _hint;

    /// <summary>Until then, a window without text is not given up.</summary>
    private TimeSpan _searchUntil = SearchLimit;

    // Used on the worker only.
    private bool _hasSharedText;
    private TextRecognizer? _recognizer;
    private UiaPage? _page;
    private bool _pageIsFirst;
    private AutomationElement? _subscribed;

    // Written on the worker, read anywhere.
    private volatile string? _chosen;
    private volatile string? _recognition;
    private volatile RequestTimes _times = new();

    private IReadOnlyList<string> _covering = [];
    private PixelRect _caret;
    private IReadOnlyList<string> _leftOut = [];
    private string _start = string.Empty;
    private PageContent? _content;

    /// <summary>Takes the place of all questions to the program while the text comes from recognition.</summary>
    private PictureWatch? _watch;

    /// <summary>Since when the program has not shared any text; null while it does.</summary>
    private TimeSpan? _missingSince = TimeSpan.Zero;

    private bool _triedRecognition;
    private TimeSpan _nextPictureCheck;
    private TimeSpan _earliestRecognition;
    private IReadOnlyList<PixelRect> _covered = [];
    private PixelRect? _windowBounds;
    private PixelRect? _sceneBounds;
    private string _title;
    private bool _forgetPage;
    private bool _wasActive;
    private int _repeats;
    private int _captures;
    private TimeSpan _nextMarkCheck;
    private TimeSpan _nextTextCheck;
    private TimeSpan _earliestTextCheck;
    private TimeSpan _nextFullCheck;
    private TimeSpan _earliestFullCheck;
    private TimeSpan? _lastContentEvent;
    private bool _canCheckLines;
    private TimeSpan _holdUntil;
    private TimeSpan? _captureAt;
    private TimeSpan _busySince;
    private bool _busy;
    private bool _wasCalm;
    private bool _disposed;

    /// <param name="window">The window of another program.</param>
    /// <param name="settings">Length and weight of the emphasis.</param>
    /// <param name="region">The area the user has selected in this window; null for the whole window.</param>
    /// <param name="isExplicit">
    /// Whether the user asked for exactly this window. Then the overlay gives up with a message if there is no text.
    /// Otherwise it keeps looking quietly, because text can appear later.
    /// </param>
    /// <param name="isHinted">Whether <see cref="Hinted"/> has been raised for this window before.</param>
    public PageOverlay(nint window, AppSettings settings, PixelRect? region, bool isExplicit, bool isHinted)
    {
        Window = window;
        _settings = settings;
        _region = region;
        _isExplicit = isExplicit;
        _isHinted = isHinted;
        _class = NativeMethods.GetClass(window);
        _title = NativeMethods.GetTitle(window);
        _ = NativeMethods.GetWindowThreadProcessId(window, out _process);
        _windowBounds = NativeMethods.GetBounds(window);

        _overlay.Show();
        _overlay.DpiChanged += (_, _) => Notify(TargetChange.Invalidated);
        NativeMethods.PlaceAbove(_overlay.Handle, window);

        _watcher = new WindowLocationWatcher(window, FollowBounds);
        _contentWatcher = new ContentEventWatcher(_process, OnContentEvent);
        _timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TickInterval };
        _timer.Tick += OnTick;
        _scheduler.Enable(_clock.Elapsed);
        _timer.Start();
    }

    /// <summary>The status or the report has changed.</summary>
    public event EventHandler? StatusChanged;

    /// <summary>The overlay has given up or its window was closed; it has to be disposed.</summary>
    public event EventHandler? Ended;

    /// <summary>The user has been told that passwords cannot be recognised in this window.</summary>
    public event EventHandler? Hinted;

    public nint Window { get; }

    public bool HasRegion => _region is not null;

    public PageOverlayStatus Status { get; private set; } = PageOverlayStatus.Searching;

    /// <summary>What the last capture found. Holds no text.</summary>
    public LayoutReport? Report { get; private set; }

    public TimeSpan CaptureTime { get; private set; }

    /// <summary>
    /// How the last capture went, for finding problems: the chosen element, the times and what covers the text. Holds
    /// no text and no titles.
    /// </summary>
    public string Diagnosis
    {
        get
        {
            var lines = new List<string>
            {
                $"captures: {_captures}",
                FormattableString.Invariant($"last capture: {CaptureTime.TotalMilliseconds:0} ms"),
                "element: " + (_chosen ?? "none"),
                "text recognition: " + (_recognition ?? "not used"),
                "selected area: " + (_region is { } region ? region : "none"),
            };
            if (Report is { } report)
            {
                lines.Add($"not emphasised: {(report.Shown == report.Total ? "none" : report)}");
                lines.AddRange(report.Problems.Select(problem => "problem: " + problem));
                lines.AddRange(_leftOut.Take(10).Select(line => "left out: " + line));
                lines.AddRange(report.Fonts.Select(font => "font: " + font));
                lines.Add("first word not found: " + (report.FirstMissed ?? "none"));
                lines.Add("first words drawn: " + _start);
                lines.Add("text cursor: " + (_caret.IsEmpty ? "none" : _caret));
                lines.AddRange(_covering.Count == 0
                    ? ["covering windows: none"]
                    : _covering.Select(window => "covering window: " + window));
            }

            lines.AddRange(_times.Describe().Select(time => "time for " + time));
            return string.Join('\n', lines);
        }
    }

    public void Configure(AppSettings settings)
    {
        _settings = settings;
        Notify(TargetChange.Invalidated);
    }

    /// <summary>Stays in an area of the screen, or emphasises the whole window again.</summary>
    public void SetRegion(PixelRect? region)
    {
        _region = region;
        Notify(TargetChange.Invalidated);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_hint is { IsOpen: true })
        {
            NoticeWindow.CloseCurrent();
        }

        _timer.Stop();
        _scheduler.Disable();
        _closing.Cancel();
        _watcher.Dispose();
        _contentWatcher.Dispose();
        _overlay.Close();
        _ = _worker.RunAsync(() => Guard(Unsubscribe));
        _ = _worker.RunAsync(() =>
        {
            _recognizer?.Dispose();
            return true;
        });
        _worker.Dispose();
    }

    /// <summary>Runs a request; the default value if the program went away or did not answer properly.</summary>
    private static T? Guard<T>(Func<T> request)
    {
        try
        {
            return request();
        }
#pragma warning disable CA1031 // Errors come from code of other programs and can be of any kind.
        catch (Exception e) when (e is not OperationCanceledException)
#pragma warning restore CA1031
        {
            // Deliberately not logged: messages could contain text from the screen.
            return default;
        }
    }

    private async void OnTick(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        if (!IsWindowAlive())
        {
            End(PageOverlayStatus.WindowClosed);
            return;
        }

        if (!FollowWindow())
        {
            return;
        }

        var now = _clock.Elapsed;
        var isCalm = _attention.IsCalm(now, NativeMethods.GetTimeSinceInput());
        if (isCalm != _wasCalm)
        {
            _wasCalm = isCalm;
            _timer.Interval = isCalm ? CalmTickInterval : TickInterval;
            _nextMarkCheck = isCalm ? _nextMarkCheck : TimeSpan.Zero;
        }

        if (_busy)
        {
            var limit = AnswerLimit + (_triedRecognition ? RecognitionLimit : TimeSpan.Zero);
            if (!_wasActive && _isExplicit && now - _busySince > SearchLimit + limit)
            {
                End(PageOverlayStatus.NotResponding);
            }
            else if ((_wasActive || !_isExplicit) && now - _busySince > limit && Status != PageOverlayStatus.NotResponding)
            {
                Notify(TargetChange.Invalidated);
                SetStatus(PageOverlayStatus.NotResponding);
            }

            return;
        }

        if (now < _holdUntil)
        {
            return;
        }

        if (now >= _captureAt)
        {
            _captureAt = null;
            _scheduler.Notify(TargetChange.Moved, now);
        }

        _busy = true;
        _busySince = now;
        try
        {
            if (_scheduler.TryBegin(now, out var ticket))
            {
                await CaptureAsync(ticket);
            }
            else if (_watch is not null)
            {
                if (_content is not null && now >= _nextPictureCheck)
                {
                    await CheckPictureAsync(_content, _watch);
                }
            }
            else if (_content is not null && now >= _nextTextCheck)
            {
                await CheckTextAsync(_content);
            }
            else if (_content is not null && now >= _nextMarkCheck)
            {
                await CheckMarksAsync(_content);
            }
        }
        catch (OperationCanceledException)
        {
            // The overlay was switched off.
        }
        finally
        {
            _busy = false;
        }
    }

    private bool IsWindowAlive()
    {
        // The number of a closed window can be given to a new one.
        _ = NativeMethods.GetWindowThreadProcessId(Window, out var process);
        return NativeMethods.IsWindow(Window) && process == _process;
    }

    /// <summary>Keeps place, order and visibility like those of the window. False if there is nothing to see.</summary>
    private bool FollowWindow()
    {
        if (!NativeMethods.IsShown(Window))
        {
            if (_overlay.IsVisible)
            {
                Notify(TargetChange.Invalidated);
                _overlay.Hide();
            }

            return false;
        }

        if (!_overlay.IsVisible)
        {
            _overlay.Show();
            _holdUntil = _clock.Elapsed + AppearTime;
            Notify(TargetChange.Invalidated);
        }

        FollowBounds();
        if (!Stacking.IsInPlace(NativeMethods.GetWindowsAbove(Window), _overlay.Handle))
        {
            NativeMethods.PlaceAbove(_overlay.Handle, Window);
        }

        return true;
    }

    private void FollowBounds()
    {
        var bounds = NativeMethods.GetBounds(Window);
        if (_disposed || bounds is not { } after || !NativeMethods.IsShown(Window))
        {
            return;
        }

        if (_windowBounds is { } before)
        {
            var change = ChangeDetector.Compare(before, after);
            if (change == TargetChange.Moved && _region is not null)
            {
                // The area stays where it is, so other words are in it now.
                change = TargetChange.Invalidated;
            }

            if (change == TargetChange.Moved && _sceneBounds is { } scene)
            {
                MoveOverlay(scene.Offset(after.Left - before.Left, after.Top - before.Top));
            }

            Notify(change);
        }

        _windowBounds = bounds;
    }

    private async Task CaptureAsync(long ticket)
    {
        _repeats = _scheduler.IsContentValid ? _repeats : 0;
        if (_overlay.IsDrawn)
        {
            // The picture of the screen must show the original.
            _overlay.Clear();
            await Task.Delay(QuietPeriod, _closing.Token);
        }

        if (Math.Abs(_overlay.Scale - NativeMethods.GetScale(Window)) > 0.01 && _windowBounds is { } bounds)
        {
            // Lets the overlay take on the scale of the window's monitor before anything is drawn for it.
            _overlay.Place(bounds);
        }

        var (settings, scale, region, isHinted) = (_settings, _overlay.Scale, _region, _isHinted);
        var acceptFields = _wasActive || _clock.Elapsed > FieldDelay;
        var forget = _forgetPage;
        _forgetPage = false;
        var started = _clock.Elapsed;
        var missingFor = _missingSince is { } since ? started - since : TimeSpan.Zero;
        _triedRecognition = acceptFields && RecognitionDecision.IsDue(missingFor, _class);
        var result = await _worker.RunAsync(() => Capture(
            settings, scale, region, isHinted, acceptFields, forget, missingFor));
        if (_disposed)
        {
            return;
        }

        var now = _clock.Elapsed;
        CaptureTime = now - started;
        var succeeded = result.Status == PageOverlayStatus.Active;
        var current = _scheduler.Complete(ticket, succeeded, retry: false, now);
        if (current)
        {
            Show(result, now);
            await SubscribeAsync();
        }
        else if (_scheduler.IsEnabled && !succeeded)
        {
            Fail(result.Status, now);
        }
    }

    private void Show(PageCapture capture, TimeSpan now)
    {
        _captures++;
        _content = capture.Content;
        _watch = capture.Watch;
        _missingSince = _watch is null ? null : _missingSince ?? now;
        _nextPictureCheck = now + PictureInterval;
        _earliestRecognition = now + RecognitionInterval;
        _covered = capture.Covered;
        _covering = capture.Covering;
        _caret = capture.Caret;
        _leftOut = capture.Content!.LeftOut ?? [];
        _start = capture.Scene!.DescribeStart();
        _nextMarkCheck = now + MarkInterval;
        _attention.Notice(now);
        PlanTextCheck(now, CaptureTime);
        PlanFullCheck(now, CaptureTime);
        _canCheckLines = true;

        MoveOverlay(capture.Scene!.Bounds);
        _overlay.ShowDrawing(capture.Drawing!);

        var isFirst = !_wasActive;
        _wasActive = true;
        Report = capture.Scene.Report;
        if (Report.LooksUnfinished && _repeats < 2)
        {
            // Perhaps the window was still being drawn.
            _repeats++;
            _captureAt = now + TimeSpan.FromMilliseconds(700);
        }

        var status = Report.Shown > 0 ? PageOverlayStatus.Active
            : Report.Total == 0 && _region is not null ? PageOverlayStatus.NothingInRegion
            : PageOverlayStatus.NothingMatched;
        SetStatus(status);
        if (isFirst && _isExplicit && status != PageOverlayStatus.Active)
        {
            NoticeWindow.Show(PageOverlayMessages.For(status, _settings), _windowBounds);
        }
    }

    private void Fail(PageOverlayStatus status, TimeSpan now)
    {
        _content = null;
        if (status is PageOverlayStatus.NoText or PageOverlayStatus.NoLanguage or PageOverlayStatus.Unclear)
        {
            _missingSince ??= now;
        }

        _forgetPage |= status != PageOverlayStatus.KeepsChanging;
        ClearOverlay();
        if (status == PageOverlayStatus.NothingInRegion)
        {
            // Nothing is wrong with the window. The user can move it or choose another area.
            if (_isExplicit && Status != status)
            {
                NoticeWindow.Show(PageOverlayMessages.For(status, _settings), _windowBounds);
            }

            SetStatus(status);
            _captureAt = now + RetryInterval;
            return;
        }

        if (status == PageOverlayStatus.AreaHint)
        {
            ShowHint(now);
            return;
        }

        var isSearching = !_wasActive && (now <= _searchUntil || (status == PageOverlayStatus.NoText && !_triedRecognition));
        if (!_wasActive && !isSearching && _isExplicit)
        {
            End(status);
            return;
        }

        if (!isSearching && status != PageOverlayStatus.KeepsChanging)
        {
            SetStatus(status);
            // In a program without text, every search goes through all of its elements.
            _captureAt = now + CheckPacing.RestAfter(
                CaptureTime, status == PageOverlayStatus.TooSlow ? SlowRetryInterval : RetryInterval);
        }
        else
        {
            _captureAt = now + CheckPacing.RestAfter(_triedRecognition ? CaptureTime : TimeSpan.Zero, SearchInterval);
        }
    }

    /// <summary>Tells what reading the area means. The first picture is taken only after the message has gone.</summary>
    private void ShowHint(TimeSpan now)
    {
        // The window can move meanwhile and lead here again.
        if (_hint is not { IsOpen: true })
        {
            _hint = NoticeWindow.Show(
                PageOverlayMessages.For(PageOverlayStatus.AreaHint, _settings), _windowBounds, HintTime, OnHintRead);
        }

        SetStatus(PageOverlayStatus.AreaHint);

        // In case another message takes its place. Then it is shown again.
        _captureAt = now + HintTime + RetryInterval;
    }

    private void OnHintRead()
    {
        if (_disposed)
        {
            return;
        }

        _isHinted = true;
        Hinted?.Invoke(this, EventArgs.Empty);
        var now = _clock.Elapsed;
        _searchUntil = now + SearchLimit;
        _captureAt = now + QuietPeriod;
    }

    /// <summary>
    /// Compares the window with the picture its text was recognised in. The program does not tell about changes: if it
    /// did, its text could have been read.
    /// </summary>
    private async Task CheckPictureAsync(PageContent content, PictureWatch watch)
    {
        var started = _clock.Elapsed;
        var covered = FindCovered(content.State.Bounds);
        var change = await _worker.RunAsync(() => Guard<PictureChange?>(
            () => watch.Compare(ScreenCapture.Take(watch.Bounds), covered)));
        if (_disposed || !ReferenceEquals(content, _content))
        {
            return;
        }

        var now = _clock.Elapsed;
        _nextPictureCheck = now + CheckPacing.RestAfter(now - started, _wasCalm ? CalmPictureInterval : PictureInterval);
        var title = NativeMethods.GetTitle(Window);
        if (change is null or PictureChange.AtText || title != _title)
        {
            _title = title;
            Notify(TargetChange.Invalidated, ContentQuietPeriod);
        }
        else if (Stacking.IsUncovered(_covered, covered)
            || (change == PictureChange.Elsewhere && now >= _earliestRecognition))
        {
            // The words shown are still right; there may be more now.
            _covered = [];
            Notify(TargetChange.Moved);
        }
    }

    private async Task CheckMarksAsync(PageContent content)
    {
        var started = _clock.Elapsed;
        var marks = await _worker.RunAsync(() => Guard(() => _page is null ? null : PageReader.ReadMarks(_page)));
        if (_disposed || !ReferenceEquals(content, _content))
        {
            return;
        }

        var now = _clock.Elapsed;
        _nextMarkCheck = now + CheckPacing.RestAfter((now - started) / 4, _wasCalm ? CalmMarkInterval : MarkInterval);

        var title = NativeMethods.GetTitle(Window);
        if (marks is null || title != _title)
        {
            // Gone, a password field now, or another page: start again.
            _title = title;
            _forgetPage = true;
            Notify(TargetChange.Invalidated);
            return;
        }

        var change = content.Marks.CompareTo(marks);
        if (change == TargetChange.Moved && _sceneBounds is not null)
        {
            MoveOverlay(marks.Bounds.Round());
        }

        if (change == TargetChange.None
            && Stacking.IsUncovered(_covered, FindCovered(content.State.Bounds)))
        {
            // Captured again to add the words that were hidden before.
            _covered = [];
            change = TargetChange.Moved;
        }

        Notify(change);
    }

    private async Task CheckTextAsync(PageContent content)
    {
        var started = _clock.Elapsed;
        var isFull = !_canCheckLines || started >= _nextFullCheck;
        var (change, isPossible) = await _worker.RunAsync(() => isFull ? (CompareAll(content), true) : CompareLines(content));
        if (_disposed || !ReferenceEquals(content, _content))
        {
            return;
        }

        var now = _clock.Elapsed;
        PlanTextCheck(now, now - started);
        if (isFull)
        {
            PlanFullCheck(now, now - started);
        }

        if (!isPossible)
        {
            // This program can only be read as a whole; do that at once.
            _canCheckLines = false;
            _nextTextCheck = now;
            return;
        }

        _forgetPage |= change is null;
        Notify(change ?? TargetChange.Invalidated, ContentQuietPeriod);
    }

    private void PlanTextCheck(TimeSpan now, TimeSpan duration)
    {
        _nextTextCheck = now + CheckPacing.RestAfter(duration, TextInterval);

        // Events may bring the check forward, but not without limit: some pages report changes all the time.
        _earliestTextCheck = now + CheckPacing.RestAfter(duration / 4, MarkInterval);
    }

    private void PlanFullCheck(TimeSpan now, TimeSpan duration)
    {
        _nextFullCheck = now + CheckPacing.RestAfter(duration, _wasCalm ? CalmFullInterval : FullInterval);
        _earliestFullCheck = now + CheckPacing.RestAfter(duration, TextInterval);
    }

    /// <summary>Something in the program has changed; perhaps the text.</summary>
    private void OnContentEvent()
    {
        if (_disposed)
        {
            return;
        }

        _lastContentEvent = _clock.Elapsed;
        if (_content is null)
        {
            _scheduler.Postpone(_clock.Elapsed, ContentQuietPeriod);
        }
        else if (_watch is not null)
        {
            _nextPictureCheck = Min(_nextPictureCheck, _clock.Elapsed + MarkInterval);
        }
        else
        {
            _nextTextCheck = Min(_nextTextCheck, _earliestTextCheck);
            _nextFullCheck = Min(_nextFullCheck, _earliestFullCheck);
        }
    }

    /// <param name="change">What has changed.</param>
    /// <param name="quietPeriod">
    /// How long to wait for the next change. By default short, but longer if the content is changing.
    /// </param>
    private void Notify(TargetChange change, TimeSpan? quietPeriod = null)
    {
        var now = _clock.Elapsed;
        if (change != TargetChange.None)
        {
            _attention.Notice(now);
        }

        if (now - _lastContentEvent < ContentQuietPeriod)
        {
            quietPeriod = ContentQuietPeriod;
        }

        _scheduler.Notify(change, now, quietPeriod);
        if (change == TargetChange.Invalidated)
        {
            _content = null;
        }

        if (!_scheduler.IsContentValid)
        {
            ClearOverlay();
        }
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

    private IReadOnlyList<PixelRect> FindCovered(PixelRect area) =>
        Stacking.FindCovered(NativeMethods.GetWindowsAbove(Window), _overlay.Handle, area);

    private void SetStatus(PageOverlayStatus status)
    {
        Status = status;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    private void End(PageOverlayStatus status)
    {
        SetStatus(status);
        Ended?.Invoke(this, EventArgs.Empty);
    }

    // Everything below runs on the worker.
    private PageCapture Capture(
        AppSettings settings,
        double overlayScale,
        PixelRect? region,
        bool isHinted,
        bool acceptFields,
        bool forgetPage,
        TimeSpan missingFor)
    {
        var times = new RequestTimes();
        _times = times;
        _recognition = null;
        try
        {
            if (forgetPage)
            {
                _page = null;
            }

            if (region is { } chosen && NativeMethods.GetBounds(Window) is { } outer && outer.Intersect(chosen).IsEmpty)
            {
                return new PageCapture(PageOverlayStatus.NothingInRegion);
            }

            if (_page is null)
            {
                var search = times.Measure("search", () => PageFinder.Find(Window, acceptFields));
                (_page, _pageIsFirst) = (search.Page, search.IsFirst);
                _chosen = null;
                if (_page is null)
                {
                    return acceptFields
                        && RecognitionDecision.ShouldRecognize(TextSearchOutcome.NoElement, missingFor, _class)
                        ? Recognize(settings, overlayScale, region, isHinted, null, times)
                        : new PageCapture(
                            search.HasPasswordField ? PageOverlayStatus.PasswordField : PageOverlayStatus.NoText);
                }
            }

            _chosen = _page.Describe();
            _page.Times = times;
            var reading = Read(_page, withLooks: true);
            if (reading.Content is not { } content)
            {
                var outcome = reading.Status == CaptureStatus.Refused ? TextSearchOutcome.Refused
                    : reading.Status == CaptureStatus.Empty ? TextSearchOutcome.Empty
                    : TextSearchOutcome.Failed;
                if (RecognitionDecision.ShouldRecognize(outcome, missingFor, _class))
                {
                    // Only the page itself: around it are menus and toolbars.
                    var page = _page.GetBounds();
                    _page = null;
                    return Recognize(settings, overlayScale, region, isHinted, page, times);
                }

                return new PageCapture(
                    outcome == TextSearchOutcome.Refused ? PageOverlayStatus.PasswordField : PageOverlayStatus.NoText);
            }

            _hasSharedText = true;

            var covering = Stacking.FindCovering(
                NativeMethods.GetWindowsAbove(Window), _overlay.Handle, content.State.Bounds);
            var caret = NativeMethods.GetCaret(Window);
            var image = times.Measure("picture", () => ScreenCapture.Take(FindTextArea(content)));

            // If anything moved between reading and taking the picture, the two do not fit together.
            if (PageReader.ReadMarks(_page) is not { } marks || content.Marks.CompareTo(marks) != TargetChange.None)
            {
                return new PageCapture(PageOverlayStatus.KeepsChanging);
            }

            var renderer = new PageRenderer(FontWeight.FromOpenTypeWeight(settings.Weight));
            var covered = covering.Select(window => window.Bounds.Intersect(content.State.Bounds)).ToList();
            var scene = times.Measure("matching", () => PageLayout.Arrange(
                content, image, covered, caret, NativeMethods.GetScale(Window), settings.Emphasis, renderer, region));
            var drawing = times.Measure("drawing", () => renderer.Draw(scene, overlayScale));
            return new PageCapture(
                PageOverlayStatus.Active, content, scene, drawing, covered, [.. covering.Select(Describe)], caret);
        }
        catch (TimeoutException)
        {
            return new PageCapture(PageOverlayStatus.TooSlow);
        }
#pragma warning disable CA1031 // Errors come from code of other programs and can be of any kind.
        catch (Exception e) when (e is not OperationCanceledException)
#pragma warning restore CA1031
        {
            // The message is deliberately left out: it could contain text from the screen.
            _recognition = _recognition is null ? null : $"{_recognition}, failed: {e.GetType().Name} 0x{e.HResult:X8}";
            _page = null;
            return new PageCapture(PageOverlayStatus.NoText);
        }
        finally
        {
            // The checks that follow must not change the times of this capture.
            if (_page is not null)
            {
                _page.Times = new RequestTimes();
            }
        }
    }

    /// <summary>
    /// Finds the text in a picture, for windows that do not share it. The order matters: first it is clear what must not
    /// be read, then a picture is taken, then it is checked that this still holds, and only then is anything recognised.
    /// </summary>
    /// <param name="settings">Length and weight.</param>
    /// <param name="overlayScale">The scale of the overlay.</param>
    /// <param name="region">The area the user has chosen, if any.</param>
    /// <param name="isHinted">Whether the user knows that passwords cannot be recognised in this window.</param>
    /// <param name="page">The only part of the window that matters, if known.</param>
    /// <param name="times">For the report.</param>
    private PageCapture Recognize(
        AppSettings settings, double overlayScale, PixelRect? region, bool isHinted, PixelRect? page, RequestTimes times)
    {
        if (NativeMethods.IsKeptOutOfPictures(Window))
        {
            _recognition = "not allowed, the window is kept out of pictures";
            return new PageCapture(PageOverlayStatus.Unclear);
        }

        var area = NativeMethods.GetContentBounds(Window).Intersect(NativeMethods.GetVirtualScreen());
        area = page is { } inner ? area.Intersect(inner) : area;
        if (area.IsEmpty)
        {
            return new PageCapture(PageOverlayStatus.NoText);
        }

        area = region is { } chosen ? area.Intersect(chosen) : area;
        if (area.IsEmpty)
        {
            return new PageCapture(PageOverlayStatus.NothingInRegion);
        }

        var budget = new ReadBudget(ReadLimit + RecognitionLimit, () => _clock.Elapsed, _closing.Token);
        var described = ReadSurfaces(area, budget, times);
        var access = SilenceDecision.Decide(
            described,
            ProgramAccess.IsAskable(Window),
            ProgramAccess.IsAnswering(Window),
            _hasSharedText,
            _class,
            hasArea: region is not null,
            isHinted);
        if (described is null)
        {
            return new PageCapture(PageOverlayStatus.Unclear);
        }

        _recognition = $"{described.Readable.Count} readable and {described.Protected.Count} protected elements, "
            + $"certain {described.IsCertain}, access {access}";
        if (access is SilenceAccess.NotAnswering)
        {
            return new PageCapture(PageOverlayStatus.NotResponding);
        }

        if (access is SilenceAccess.Unclear or SilenceAccess.OnlyInArea)
        {
            return new PageCapture(described.IsCertain && described.HasPassword ? PageOverlayStatus.PasswordField
                : access == SilenceAccess.OnlyInArea ? PageOverlayStatus.Silent
                : PageOverlayStatus.Unclear);
        }

        _recognizer ??= times.Measure("start of text recognition", TextRecognizer.TryCreate);
        if (_recognizer is null)
        {
            _recognition += ", no language pack";
            return new PageCapture(PageOverlayStatus.NoLanguage);
        }

        if (access == SilenceAccess.HintFirst)
        {
            return new PageCapture(PageOverlayStatus.AreaHint);
        }

        // Known fields stay out in any case.
        var map = access == SilenceAccess.Open ? described.Open(area) : described;

        var covering = Stacking.FindCovering(NativeMethods.GetWindowsAbove(Window), _overlay.Handle, area);
        var covered = covering.Select(window => window.Bounds.Intersect(area)).ToList();
        var image = times.Measure("picture", () => ScreenCapture.Take(area));
        if (ReadSurfaces(area, budget, times) is not { } after
            || !described.Matches(after)
            || (access == SilenceAccess.Open && !ProgramAccess.IsAnswering(Window))
            || !covered.SequenceEqual(FindCovered(area)))
        {
            // A password field could have come into view just before the picture.
            return new PageCapture(PageOverlayStatus.KeepsChanging);
        }

        var words = times.Measure("text recognition", () =>
        {
            var picture = RecognitionPicture.Create(image, map, covered, _recognizer.MaximumSide);
            return _recognizer.Recognize(picture, budget);
        });
        _recognition += $", language {_recognizer.Language}, {words.Count} words found";

        var scene = times.Measure("matching", () => RecognizedLayout.Arrange(
            words, image, map, covered, settings.Emphasis, settings.Weight));
        if (scene.Report.Total < RecognitionDecision.MinimumWords)
        {
            return new PageCapture(region is not null ? PageOverlayStatus.NothingInRegion
                : map.HasPassword ? PageOverlayStatus.PasswordField
                : PageOverlayStatus.NoText);
        }

        var caret = NativeMethods.GetCaret(Window);
        var watch = new PictureWatch(
            image, scene.Lines, scene.Patches.Select(patch => patch.Area), map, caret.IsEmpty ? [] : [caret.Grow(1)]);

        // Recognition takes long enough for the user to scroll.
        if (watch.Compare(ScreenCapture.Take(area), covered) == PictureChange.AtText)
        {
            return new PageCapture(PageOverlayStatus.KeepsChanging);
        }

        var content = new PageContent(new PageState(area, []), [], map.Protected, new PageMarks(area, []));
        var drawn = new PageScene(image.Bounds, [], scene.Report) { Patches = scene.Patches };
        var drawing = times.Measure(
            "drawing", () => new PageRenderer(FontWeight.FromOpenTypeWeight(settings.Weight)).Draw(drawn, overlayScale));
        return new PageCapture(
            PageOverlayStatus.Active, content, drawn, drawing, covered, [.. covering.Select(Describe)], caret, watch);
    }

    /// <summary>
    /// What the window says about a part of it. Null if asking failed, which must not look like a window without anything to
    /// say.
    /// </summary>
    private SurfaceMap? ReadSurfaces(PixelRect area, ReadBudget budget, RequestTimes times)
    {
        try
        {
            return times.Measure("surfaces", () => SurfaceReader.Read(Window, area, budget));
        }
#pragma warning disable CA1031 // Errors come from code of other programs and can be of any kind.
        catch (Exception e) when (e is not OperationCanceledException and not TimeoutException)
#pragma warning restore CA1031
        {
            // Without the message: it could contain text from the screen. If the time is over, the caller says so.
            _recognition = $"asking for the elements failed: {e.GetType().Name} 0x{e.HResult:X8}";
            return null;
        }
    }

    /// <summary>Class, program and place of a window. Never its title: it can be private.</summary>
    private static string Describe(StackedWindow window)
    {
        _ = NativeMethods.GetWindowThreadProcessId(window.Handle, out var id);
        var name = Guard(() =>
        {
            using var process = Process.GetProcessById((int)id);
            return process.ProcessName;
        });
        return $"{NativeMethods.GetClass(window.Handle)} of {name ?? "unknown"} at {window.Bounds}";
    }

    private PageResult Read(UiaPage page, bool withLooks)
    {
        var budget = StartBudget(page);
        return PageReader.Read(page, withLooks, budget);
    }

    private ReadBudget StartBudget(UiaPage page)
    {
        var budget = new ReadBudget(ReadLimit, () => _clock.Elapsed, _closing.Token);
        page.Budget = budget;
        return budget;
    }

    /// <summary>Reads all visible text again. Null if the page is gone.</summary>
    private TargetChange? CompareAll(PageContent content) => Guard<TargetChange?>(() =>
        _page is null || (_pageIsFirst && !PageFinder.IsStillInFront(Window, _page))
            ? null
            : Read(_page, withLooks: false).Content is { } now ? content.State.CompareTo(now.State) : null);

    /// <summary>Compares only the lines read before. A line that cannot be asked any more has changed.</summary>
    private (TargetChange? Change, bool IsPossible) CompareLines(PageContent content)
    {
        var isPossible = true;
        var change = Guard<TargetChange?>(() =>
        {
            var result = _page is null ? null : PageReader.CheckLines(_page, content, StartBudget(_page));
            isPossible = _page is null || result is not null;
            return result;
        });
        return (change, isPossible);
    }

    private static PixelRect FindTextArea(PageContent content)
    {
        var bounds = content.State.Bounds;
        var (left, top, right, bottom) = (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);
        foreach (var run in content.Runs)
        {
            left = Math.Min(left, run.Bounds.Left - 4);
            top = Math.Min(top, run.Bounds.Top);
            right = Math.Max(right, run.Bounds.Right + 4);
            bottom = Math.Max(bottom, run.Bounds.Bottom + (run.Bounds.Height / 2));
        }

        var area = new PixelRect(left, top, right - left, bottom - top).Intersect(bounds);
        return area.IsEmpty ? bounds : area;
    }

    private async Task SubscribeAsync() => await _worker.RunAsync(() => Guard(() =>
    {
        if (_page is { } page && !ReferenceEquals(_subscribed, page.Element))
        {
            Unsubscribe();
            _subscribed = page.Element;
            UiAutomation.AddAutomationEventHandler(
                TextPattern.TextChangedEvent, page.Element, TreeScope.Element, OnTextChanged);
            UiAutomation.AddAutomationPropertyChangedEventHandler(
                page.Element, TreeScope.Element, OnScrolled, ScrollPattern.VerticalScrollPercentProperty);
        }

        return true;
    }));

    private bool Unsubscribe()
    {
        if (_subscribed is { } element)
        {
            _subscribed = null;
            UiAutomation.RemoveAutomationEventHandler(TextPattern.TextChangedEvent, element, OnTextChanged);
            UiAutomation.RemoveAutomationPropertyChangedEventHandler(element, OnScrolled);
        }

        return true;
    }

    private void OnTextChanged(object sender, AutomationEventArgs e) => _overlay.Dispatcher.BeginInvoke(
        DispatcherPriority.Send, OnContentEvent);

    private void OnScrolled(object sender, AutomationPropertyChangedEventArgs e) => _overlay.Dispatcher.BeginInvoke(
        DispatcherPriority.Send, () => _nextMarkCheck = TimeSpan.Zero);

    private static TimeSpan Min(TimeSpan first, TimeSpan second) => first < second ? first : second;

    private sealed record PageCapture(
        PageOverlayStatus Status,
        PageContent? Content = null,
        PageScene? Scene = null,
        Drawing? Drawing = null,
        IReadOnlyList<PixelRect>? CoveredAreas = null,
        IReadOnlyList<string>? CoveringWindows = null,
        PixelRect Caret = default,
        PictureWatch? Watch = null)
    {
        public IReadOnlyList<PixelRect> Covered => CoveredAreas ?? [];

        public IReadOnlyList<string> Covering => CoveringWindows ?? [];

        public override string ToString() => $"{nameof(PageCapture)} ({Status})";
    }
}
