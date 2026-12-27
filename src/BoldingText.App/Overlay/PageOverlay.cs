using System.Diagnostics;
using System.Windows;
using BoldingText.App.Automation;
using BoldingText.App.Interop;
using BoldingText.App.Recognition;
using BoldingText.Core.Capture;
using BoldingText.Core.Geometry;
using BoldingText.Core.Imaging;
using BoldingText.Core.Layout;
using BoldingText.Core.Recognition;
using BoldingText.Core.Settings;
using BoldingText.Core.Tracking;

namespace BoldingText.App.Overlay;

/// <summary>
/// Emphasises the text in one window until it is disposed. Lives on the UI thread, which only decides and shows; everything
/// that takes time runs on workers.
/// </summary>
/// <remarks>
/// Two things happen side by side. <b>Looking</b> compares pictures, many times a second: words that are unchanged keep
/// their emphasis, words that have moved take it along, and only the others lose it. <b>Reading</b> asks the program for its
/// text or recognises it, which takes much longer. It never hides anything: its result is added when it is there.
/// </remarks>
internal sealed class PageOverlay : IDisposable
{
    /// <summary>Longest time for reading, checked between requests.</summary>
    private static readonly TimeSpan ReadLimit = TimeSpan.FromSeconds(3);

    /// <summary>If a single request takes longer, text recognition goes on without the program.</summary>
    private static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(4);

    /// <summary>Longest time for recognising text, including the wait for other windows.</summary>
    private static readonly TimeSpan RecognitionLimit = TimeSpan.FromSeconds(10);

    /// <summary>Browsers prepare their pages only when the first program asks, which takes a moment.</summary>
    private static readonly TimeSpan SearchInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>A program without text is asked seldom whether it has some now: every search goes through all of it.</summary>
    private static readonly TimeSpan SearchAgainInterval = TimeSpan.FromSeconds(10);

    /// <summary>Windows that come back are animated; before that ends, their text is not where it belongs.</summary>
    private static readonly TimeSpan AppearTime = TimeSpan.FromMilliseconds(400);

    /// <summary>While a window is dragged, pictures show it where it was a moment ago.</summary>
    private static readonly TimeSpan MoveTime = TimeSpan.FromMilliseconds(100);

    /// <summary>Menus fade out: they can still be seen when Windows says that they are gone.</summary>
    private static readonly TimeSpan FadeTime = TimeSpan.FromMilliseconds(250);

    /// <summary>Time for a browser to tell the new places after scrolling, and how often it is asked meanwhile.</summary>
    private static readonly TimeSpan CatchUpTime = TimeSpan.FromMilliseconds(600);

    private static readonly TimeSpan CatchUpInterval = TimeSpan.FromMilliseconds(25);

    /// <summary>If words have not moved or changed for this long, they rest.</summary>
    private static readonly TimeSpan PauseTime = TimeSpan.FromMilliseconds(100);

    /// <summary>Lines at the edge of a part of the picture would be cut.</summary>
    private const double LineMargin = 40;

    private readonly OverlayWindow _overlay = new();
    private readonly AutomationWorker _eye;
    private readonly RecognitionService _recognition;
    private readonly AutomationWorker _worker = new();
    private readonly WindowLocationWatcher _watcher;
    private readonly ShownWindowWatcher _shownWatcher;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly CancellationTokenSource _closing = new();
    private readonly uint _process;
    private readonly string _class;

    // Only for looking, which runs one after the other.
    private readonly ChangeMap _map = new();
    private readonly WordMemory _memory = new();
    private readonly List<(PixelRect Area, TimeSpan LastSeen)> _recentlyCovered = [];
    private IReadOnlyList<PixelRect> _lastCovered = [];

    private AppSettings _settings;
    private AppSettings? _shownSettings;
    private IReadOnlyList<ShownWord> _words = [];

    /// <summary>The picture in which <see cref="_words"/> have their places.</summary>
    private ScreenImage? _picture;

    /// <summary>What was read and is not shown yet.</summary>
    private Reading? _reading;
    private UnreadContent _unread;

    private PixelRect? _bounds;
    private IReadOnlyList<PixelRect> _covered = [];
    private bool _isFront;
    private bool _isLooking;
    private bool _isReading;
    private bool _disposed;
    private TimeSpan _nextLook;

    /// <summary>The next look as decided after the last one, if nothing has put it off since.</summary>
    private TimeSpan _calmLook;
    private TimeSpan _lookedAt;
    private TimeSpan _busy;
    private TimeSpan _lastChange;
    private TimeSpan _changingSince;
    private TimeSpan _lastReading;
    private TimeSpan _readingTime;

    // About the way to the text.
    private Task? _hanging;
    private bool _recognizes;

    /// <summary>Ends the present question to the program if it began while the text was at rest.</summary>
    private CancellationTokenSource? _restReading;

    /// <summary>How many readings in a row came at a bad moment.</summary>
    private int _repeats;
    private TimeSpan? _missingSince = TimeSpan.Zero;
    private TimeSpan? _retryAt = TimeSpan.Zero;
    private TimeSpan _searchAt;

    /// <summary>The part of the window whose changes matter; empty for all of it.</summary>
    private PixelRect _readable;

    /// <summary>Whether Windows lets the overlay stay above all usual windows.</summary>
    private bool _canStayOnTop = true;

    // For the report.
    private readonly Queue<string> _placements = [];
    private readonly Queue<string> _changes = [];
    private volatile string? _chosen;
    private volatile RequestTimes _times = new();
    private LayoutReport? _report;
    private IReadOnlyList<string> _leftOut = [];
    private string _start = string.Empty;
    private PixelRect _caret;
    private int _total;
    private (int Readings, int Looks, int Drawn, int Moved, int Gone, int Back, int Raised) _counts;
    private (TimeSpan Last, TimeSpan Longest, TimeSpan Waited) _lookTime;

    // Used on the worker only.
    private UiaPage? _page;
    private string _title = string.Empty;

    /// <summary>What came of the last reading if not a single word was in its place; otherwise null.</summary>
    private volatile LayoutReport? _notMatched;

    /// <param name="window">The window.</param>
    /// <param name="settings">Length and weight of the emphasis.</param>
    /// <param name="eye">Takes and compares pictures for all windows.</param>
    /// <param name="recognition">Recognises text for all windows.</param>
    public PageOverlay(nint window, AppSettings settings, AutomationWorker eye, RecognitionService recognition)
    {
        Window = window;
        _settings = settings;
        _eye = eye;
        _recognition = recognition;
        _class = NativeMethods.GetClass(window);
        _ = NativeMethods.GetWindowThreadProcessId(window, out _process);
        _overlay.Show();
        IsSupported = _overlay.CanBeLeftOut;

        // On a monitor with another scale, WPF gives its window another size.
        _overlay.DpiChanged += (_, _) => _overlay.Dispatcher.BeginInvoke(() =>
        {
            if (!_disposed && _bounds is { } place)
            {
                _overlay.Place(place);
            }
        });
        NativeMethods.PlaceAbove(_overlay.Handle, window);
        _watcher = new WindowLocationWatcher(window, FollowBounds);
        _shownWatcher = new ShownWindowWatcher(_process, () => OrderChanged?.Invoke(this, EventArgs.Empty));
        FollowBounds();
        _nextLook = TimeSpan.Zero;
    }

    /// <summary>What <see cref="Shown"/>, <see cref="Total"/> or the report say has changed.</summary>
    public event EventHandler? Changed;

    /// <summary>The program has shown a window, which may lie between its main window and the overlay.</summary>
    public event EventHandler? OrderChanged;

    public nint Window { get; }

    /// <summary>Whether Windows can keep the overlay out of the pictures of the original.</summary>
    public bool IsSupported { get; }

    /// <summary>False once the window is closed. Windows can give its number to a new one.</summary>
    public bool IsAlive
    {
        get
        {
            _ = NativeMethods.GetWindowThreadProcessId(Window, out var process);
            return NativeMethods.IsWindow(Window) && process == _process;
        }
    }

    /// <summary>The emphasised words.</summary>
    public int Shown => _words.Sum(word => word.Drawing.Words);

    /// <summary>All words that were found.</summary>
    public int Total => Math.Max(_total, Shown);

    /// <summary>Whether reading has ended at least once, with or without text.</summary>
    public bool HasRead { get; private set; }

    /// <summary>Whether the text can only come from recognition.</summary>
    public bool NeedsRecognition => _recognizes;

    /// <summary>For how long nothing has moved or changed.</summary>
    public TimeSpan Rest => _clock.Elapsed - _lastChange;

    /// <summary>How it went so far, for finding problems. Holds no text and no titles.</summary>
    public string Describe()
    {
        var lines = new List<string>
        {
            $"captures: {_counts.Readings}",
            FormattableString.Invariant($"last capture: {_readingTime.TotalMilliseconds:0} ms"),
            $"looks: {_counts.Looks}",
            FormattableString.Invariant($"last look: {_lookTime.Last.TotalMilliseconds:0} ms, longest {_lookTime.Longest.TotalMilliseconds:0} ms; the last one waited {_lookTime.Waited.TotalMilliseconds:0} ms for its picture"),
            $"changes on screen: {_counts.Drawn}",
            $"words moved: {_counts.Moved}",
            $"words gone: {_counts.Gone}",
            $"words back: {_counts.Back}",
            $"overlay put back in place: {_counts.Raised}",
            "overlay placed: " + (_placements.Count == 0 ? "never" : string.Join(", ", _placements)),
            "changes: " + (_changes.Count == 0 ? "none" : string.Join(", ", _changes)),
            "element: " + (_chosen ?? "none"),
            "text recognition: " + (!_recognizes ? "not used" : _recognition.IsAvailable == false ? "no language pack" : "used"),
            "covering windows: " + (_covered.Count == 0 ? "none" : string.Join(" + ", _covered)),
        };
        if (_report is { } report)
        {
            lines.Add($"not emphasised: {(report.Shown == report.Total ? "none" : report)}");
            lines.AddRange(report.Problems.Select(problem => "problem: " + problem));
            lines.AddRange(_leftOut.Take(10).Select(line => "left out: " + line));
            lines.AddRange(report.Fonts.Select(font => "font: " + font));
            lines.Add("first word not found: " + (report.FirstMissed ?? "none"));
            lines.Add("first words drawn: " + _start);
            lines.Add("text cursor: " + (_caret.IsEmpty ? "none" : _caret));
        }

        lines.AddRange(_times.Describe().Select(time => "time for " + time));
        return string.Join('\n', lines);
    }

    /// <summary>What is shown stays until everything has been read with the new settings.</summary>
    public void Configure(AppSettings settings)
    {
        _settings = settings;
        _retryAt = _clock.Elapsed;
    }

    /// <summary>Called many times a second.</summary>
    /// <param name="windows">All windows that can be seen, from the top one to the lowest.</param>
    /// <param name="isFront">Whether this is the one in front.</param>
    /// <param name="sinceInput">Time since the last input anywhere on the computer.</param>
    public void Tick(IReadOnlyList<StackedWindow> windows, bool isFront, TimeSpan sinceInput)
    {
        if (_disposed)
        {
            return;
        }

        var now = _clock.Elapsed;
        if (isFront && !_isFront)
        {
            _nextLook = Min(_nextLook, now);
        }

        _isFront = isFront;
        if (isFront && _nextLook == _calmLook && sinceInput < now - _lookedAt)
        {
            // Somebody has just scrolled or typed. How long to wait was decided before that.
            _nextLook = Min(_nextLook, _lookedAt + Pacing.RestAfterLook(_busy, isFront, now - _lastChange, sinceInput));
        }

        var target = windows.FirstOrDefault(window => window.Handle == Window);
        if (target.Handle != Window)
        {
            // Minimised or on another desktop. The words are kept: most often they are still right afterwards.
            if (_overlay.IsVisible)
            {
                _overlay.Hide();
            }

            _nextLook = now + AppearTime;
            return;
        }

        FollowBounds();
        var above = Stacking.Above(windows, Window);
        KeepOrder(target, above);

        if (_bounds is not { } bounds)
        {
            return;
        }

        var covered = Stacking.FindCovered(above, _overlay.Handle, bounds);
        if (Stacking.IsHidden(bounds, covered))
        {
            return;
        }

        _covered = [.. covered.Select(area => area.Offset(-bounds.Left, -bounds.Top))];
        if (!_isLooking && now >= _nextLook)
        {
            LookAsync(sinceInput);
        }

        if (!_isReading && _reading is null && _picture is not null && IsReadingDue(now))
        {
            ReadAsync();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _closing.Cancel();
        _watcher.Dispose();
        _shownWatcher.Dispose();
        _overlay.Close();
        _worker.Dispose();
    }

    private static double Milliseconds(long timestamp) => timestamp * 1000.0 / Stopwatch.Frequency;

    private static void Remember(Queue<string> entries, int maximum, string entry)
    {
        entries.Enqueue(entry);
        while (entries.Count > maximum)
        {
            entries.Dequeue();
        }
    }

    private static TimeSpan Min(TimeSpan first, TimeSpan second) => first < second ? first : second;

    private static TimeSpan Max(TimeSpan first, TimeSpan second) => first > second ? first : second;

    /// <summary>
    /// Puts the overlay back above its window if it is not there. Can be called at any time, with the windows of this moment.
    /// </summary>
    public void KeepOrder(IReadOnlyList<StackedWindow> windows)
    {
        var target = windows.FirstOrDefault(window => window.Handle == Window);
        if (!_disposed && target.Handle == Window)
        {
            KeepOrder(target, Stacking.Above(windows, Window));
        }
    }

    private void KeepOrder(StackedWindow target, IReadOnlyList<StackedWindow> above)
    {
        if (!_overlay.IsVisible)
        {
            return;
        }

        var onTop = _canStayOnTop && Stacking.BelongsOnTop(target, above, _overlay.Handle);
        var fault = Stacking.FindFault(above, _overlay.Handle, onTop);
        if (fault == OrderFault.None)
        {
            return;
        }

        if (!onTop || !NativeMethods.PlaceOnTop(_overlay.Handle, Window))
        {
            _canStayOnTop &= !onTop;
            NativeMethods.PlaceAbove(_overlay.Handle, Window);
        }

        // Only the first two could be seen.
        _counts.Raised += fault == OrderFault.CouldSink ? 0 : 1;

        // The clock of the computer, so that another program can compare it with its own times.
        Remember(_placements, 8, FormattableString.Invariant($"{Milliseconds(Stopwatch.GetTimestamp()):0} {fault}"));

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The overlay always lies exactly on the window, so its words move along at once.</summary>
    private void FollowBounds()
    {
        if (_disposed || NativeMethods.IsIconic(Window) || NativeMethods.GetBounds(Window) is not { IsEmpty: false } bounds
            || bounds == _bounds)
        {
            return;
        }

        _overlay.Place(bounds);
        if (_bounds is { } before && before.HasSameSizeAs(bounds))
        {
            _nextLook = _clock.Elapsed + MoveTime;
        }

        _bounds = bounds;
    }

    /// <summary>Compares the window with what is shown, and takes in what was read.</summary>
    private async void LookAsync(TimeSpan sinceInput)
    {
        _isLooking = true;
        var started = _clock.Elapsed;
        try
        {
            var (words, before, reading, readable) = (_words, _picture, _reading, _readable);
            var replaceAll = reading is not null && reading.Settings != _shownSettings;
            var look = await _eye.RunAsync(
                () => Look(words, before, reading, replaceAll, readable), isUrgent: _isFront);
            var now = _clock.Elapsed;
            var busy = _isFront && look is not null ? now - started - look.Waited : now - started;
            _nextLook = _calmLook = Max(_nextLook, now + Pacing.RestAfterLook(busy, _isFront, now - _lastChange, sinceInput));
            (_lookedAt, _busy) = (now, busy);
            if (_disposed || look is null)
            {
                return;
            }

            _counts.Looks++;
            _lookTime = (now - started, Max(now - started, _lookTime.Longest), look.Waited);
            (_words, _picture, _unread) = (look.Words, look.Picture, look.Unread);
            var drawn = _overlay.ShowWords(look.Words);
            if (!_overlay.IsVisible)
            {
                // Only now it is certain that the words are still right.
                _overlay.Reappear();
                KeepOrder(NativeMethods.GetWindows());
            }

            _counts = _counts with
            {
                Drawn = _counts.Drawn + drawn,
                Moved = _counts.Moved + look.Moved,
                Gone = _counts.Gone + look.Gone,
                Back = _counts.Back + look.Back,
            };
            if (reading is not null)
            {
                _reading = null;
                _shownSettings = reading.Settings;
                _counts.Readings++;
                TakeReport(reading);
            }

            if (look.HasChanged)
            {
                _changingSince = MovingFor(now) > TimeSpan.Zero ? _changingSince : now;
                _lastChange = now;
                if (look.Moved > 0 && _restReading is { } outdated)
                {
                    // It began while everything was at rest. Its places are out of date, and it would hold up the next one.
                    outdated.Cancel();
                }

                _nextLook = Min(_nextLook, now + Pacing.RestAfterLook(busy, _isFront, TimeSpan.Zero, sinceInput));
            }

            if (drawn > 0)
            {
                // With the same clock as for the placements. The second time is that of the picture.
                Remember(_changes, 40, FormattableString.Invariant(
                    $"{Milliseconds(Stopwatch.GetTimestamp()):0} picture {Milliseconds(look.Taken):0} moved {look.Moved} gone {look.Gone} back {look.Back} shown {look.Words.Count}"));
            }

            if (drawn > 0 || reading is not null)
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (OperationCanceledException)
        {
            // The app is closing.
        }
        finally
        {
            _isLooking = false;
        }
    }

    /// <summary>Runs on the worker for pictures. Null if there is none, for example because the window has just moved.</summary>
    private LookResult? Look(
        IReadOnlyList<ShownWord> words,
        ScreenImage? before,
        Reading? reading,
        bool replaceAll,
        PixelRect readable)
    {
        // Asked before and after, because a menu can open just now.
        var coveredBefore = FindCovered();
        var waited = TimeSpan.Zero;
        if (Guard(() => ScreenCapture.TakeWindow(Window, out waited)) is not { } now)
        {
            return null;
        }

        var (time, taken) = (_clock.Elapsed, Stopwatch.GetTimestamp());
        IReadOnlyList<PixelRect> covered = AddRecent([.. coveredBefore, .. FindCovered()], time);
        if (before is null || !now.IsSameIn(before, PixelArea.Around(now.Bounds, now)))
        {
            _map.Look(now, time);
        }

        var follow = _memory.Follow(
            words, now, covered, Stacking.AreStillCovered(_lastCovered, covered) ? before : null, time);
        _lastCovered = covered;
        Forget(follow.Gone);
        var result = follow.Words;
        if (reading is not null)
        {
            // The window may have moved on since the picture in which the words were found.
            var read = WordFollower.Follow(reading.Words, now, covered, reading.Picture);
            result = WordFollower.Merge(result, read.Words, replaceAll);
            if (replaceAll)
            {
                // Words that are covered now have not been read with these settings.
                _map.Forget(now.Bounds);
                _memory.Clear();
            }

            if (!reading.IsRepeated)
            {
                _map.MarkRead(reading.Picture, reading.Area);
            }

            Forget(read.Gone);
            _memory.Add(
                reading.Words.ExceptBy(
                    read.Words.Select(word => word.Drawing), word => word.Drawing, ReferenceEqualityComparer.Instance),
                time);
            Forget(reading.Unsteady);
            readable = reading.Readable;
        }

        var unread = _map.FindUnread(time, readable.IsEmpty ? now.Bounds : readable, covered);
        return new LookResult(result, now, unread, follow.Moved, follow.Gone.Count, follow.Back, follow.HasChanged, waited, taken);

        void Forget(IReadOnlyList<PixelRect> areas)
        {
            foreach (var area in areas)
            {
                _map.Forget(area);
            }
        }
    }

    /// <summary>What other windows cover, relative to this one. Can be called on any thread.</summary>
    private List<PixelRect> FindCovered() => NativeMethods.GetBounds(Window) is { } bounds
        ?
        [
            .. Stacking.FindCovered(Stacking.Above(NativeMethods.GetWindows(), Window), _overlay.Handle, bounds)
                .Select(area => area.Offset(-bounds.Left, -bounds.Top)),
        ]
        : [];

    private List<PixelRect> AddRecent(IReadOnlyList<PixelRect> covered, TimeSpan now)
    {
        _recentlyCovered.RemoveAll(entry => covered.Contains(entry.Area) || now - entry.LastSeen > FadeTime);
        _recentlyCovered.AddRange(covered.Distinct().Select(area => (area, now)));
        return [.. _recentlyCovered.Select(entry => entry.Area)];
    }

    private void TakeReport(Reading reading)
    {
        _readable = reading.Readable;
        if (reading.Report is { } report)
        {
            var isWhole = reading.Area == reading.Picture.Bounds;
            (_report, _leftOut, _start, _caret) = (report, reading.LeftOut, reading.Start, reading.Caret);
            _total = isWhole ? report.Total + reading.Known : Math.Max(_total, Shown);
        }
    }

    /// <summary>For how long words have been moving or changing without a pause; zero if they rest.</summary>
    private TimeSpan MovingFor(TimeSpan now) => _lastChange > TimeSpan.Zero && now - _lastChange < PauseTime
        ? now - _changingSince + TimeSpan.FromTicks(1)
        : TimeSpan.Zero;

    private bool IsReadingDue(TimeSpan now)
    {
        var movingFor = MovingFor(now);
        if (_retryAt is { } retry)
        {
            return now >= retry && (movingFor == TimeSpan.Zero || movingFor > ReadLimit);
        }

        return Pacing.IsReadingDue(_unread, now - _lastReading, _readingTime, _isFront, movingFor);
    }

    private async void ReadAsync()
    {
        _isReading = true;
        var started = _clock.Elapsed;
        try
        {
            var settings = _settings;
            var area = _retryAt is null && _recognizes ? _unread.Resting : default;
            _retryAt = null;
            var times = _times = new RequestTimes();
            var (reading, outcome) = _recognizes && started < _searchAt
                ? (null, TextSearchOutcome.NoElement)
                : await AskProgramAsync(settings, times, started);
            if (outcome == TextSearchOutcome.Found)
            {
                (_recognizes, _missingSince) = (false, null);
            }
            else
            {
                _missingSince ??= started;
                if (started >= _searchAt)
                {
                    _searchAt = _clock.Elapsed + Max(SearchAgainInterval, 20 * (_clock.Elapsed - started));
                }

                _recognizes = _recognizes
                    || RecognitionDecision.ShouldRecognize(outcome, started - _missingSince.Value, _class);
                if (_recognizes)
                {
                    reading = await RecognizeAsync(settings, area, times);
                }
            }

            if (_disposed)
            {
                return;
            }

            _readingTime = _clock.Elapsed - started;
            Remember(_changes, 40, FormattableString.Invariant(
                $"{Milliseconds(Stopwatch.GetTimestamp()):0} read for {_readingTime.TotalMilliseconds:0} ms: {outcome} {reading?.Report?.Shown ?? 0} of {reading?.Report?.Total ?? 0} words, {reading?.Known ?? 0} known"));
            _lastReading = _clock.Elapsed;
            HasRead |= reading is not null || _recognizes;
            _reading = reading;
            if (reading is null && !_recognizes)
            {
                var wait = outcome == TextSearchOutcome.Found ? PauseTime : SearchInterval;
                (_searchAt, _retryAt) = (TimeSpan.Zero, _clock.Elapsed + wait);
            }
            else if (reading is null)
            {
                // Nothing to read, or not on this computer. The next change is a reason to try again, not too soon.
                _retryAt = _clock.Elapsed + SearchAgainInterval;
            }

            // The words that were not found may have been on their way.
            var report = _notMatched ?? reading?.Report;
            var isRepeated = outcome is TextSearchOutcome.Found or TextSearchOutcome.NotMatched && !_recognizes && report is not null
                && Pacing.ShouldRepeat(report.Total, report[SkipReason.Place] + (reading?.Unsteady.Count ?? 0), _repeats);
            _repeats = isRepeated ? _repeats + 1 : 0;
            if (isRepeated)
            {
                _retryAt = _clock.Elapsed + CatchUpInterval;
                _reading = reading is null ? null : reading with { IsRepeated = true };
            }

            if (_settings != settings)
            {
                _retryAt = _clock.Elapsed;
            }

            if (reading is not null)
            {
                _nextLook = Min(_nextLook, _clock.Elapsed);
            }
            else
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (OperationCanceledException)
        {
            // The overlay was switched off.
        }
        finally
        {
            _isReading = false;
        }
    }

    /// <summary>Asks the program for its text. If it hangs, only a worker waits for it.</summary>
    private async Task<(Reading? Reading, TextSearchOutcome Outcome)> AskProgramAsync(
        AppSettings settings, RequestTimes times, TimeSpan started)
    {
        if (_hanging is { IsCompleted: false })
        {
            return (null, TextSearchOutcome.Failed);
        }

        var isBrowser = RecognitionDecision.PreparesLate(_class);
        var acceptFields = !isBrowser || started - (_missingSince ?? TimeSpan.Zero) >= RecognitionDecision.BrowserFieldDelay;
        using var interruption = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        var token = interruption.Token;
        _restReading = MovingFor(started) == TimeSpan.Zero && settings == _shownSettings ? interruption : null;
        try
        {
            // After a change of the settings, everything has to be read again.
            var skipsKnown = settings == _shownSettings;
            var asking = _worker.RunAsync(() => Ask(settings, acceptFields, skipsKnown, times, token));
            if (await Task.WhenAny(asking, Task.Delay(AnswerLimit, _closing.Token)) != asking)
            {
                _closing.Token.ThrowIfCancellationRequested();
                _hanging = asking;
                return (null, TextSearchOutcome.Failed);
            }

            return await asking;
        }
        catch (OperationCanceledException) when (!_closing.IsCancellationRequested)
        {
            // The text is there, so it is only a matter of trying again.
            return (null, TextSearchOutcome.Found);
        }
        finally
        {
            _restReading = null;
        }
    }

    /// <summary>Runs on the worker of this window.</summary>
    private (Reading? Reading, TextSearchOutcome Outcome) Ask(
        AppSettings settings, bool acceptFields, bool skipsKnown, RequestTimes times, CancellationToken token)
    {
        try
        {
            _notMatched = null;
            var title = NativeMethods.GetTitle(Window);
            if (title != _title)
            {
                // Perhaps another page. Browsers keep the old one without telling that it is hidden.
                (_title, _page) = (title, null);
            }

            _page ??= times.Measure("search", () => PageFinder.Find(Window, acceptFields));
            _chosen = _page?.Describe();
            if (_page is null)
            {
                return (null, TextSearchOutcome.NoElement);
            }

            _page.Times = times;
            var before = ScreenCapture.TakeWindow(Window);
            var budget = new ReadBudget(ReadLimit, () => _clock.Elapsed, token);
            _page.Budget = budget;
            var (begin, known) = (_clock.Elapsed, 0);
            var found = PageReader.Read(_page, budget, IsOutdated, skipsKnown ? IsKnown : null);
            if (found is null)
            {
                _page = null;
                return (null, TextSearchOutcome.Empty);
            }

            var caret = NativeMethods.GetCaret(Window);
            if (NativeMethods.GetBounds(Window) is not { } bounds
                || before is null
                || times.Measure("picture", () => ScreenCapture.TakeWindow(Window)) is not { } image
                || image.Bounds != before.Bounds)
            {
                // Moved or resized meanwhile. The text is there, so it is only a matter of trying again.
                return (null, TextSearchOutcome.Found);
            }

            var covered = FindCovered();
            var content = found.Offset(-bounds.Left, -bounds.Top);
            caret = caret.IsEmpty ? default : caret.Offset(-bounds.Left, -bounds.Top);
            var renderer = new PageRenderer(FontWeight.FromOpenTypeWeight(settings.Weight));
            var scene = times.Measure("matching", () => PageLayout.Arrange(
                content, image, covered, caret, NativeMethods.GetScale(Window), settings.Emphasis, renderer));
            if (known == 0 && scene.Report is { Shown: 0, Total: > 5 })
            {
                _notMatched = scene.Report;
                _page = null;
                return (null, TextSearchOutcome.NotMatched);
            }

            // The program tells its lines one after the other. Where the picture has changed meanwhile, they may not belong
            // together.
            var words = ShownWord.From(scene.Chunks, image);
            var steady = words.Where(word => image.IsSameIn(before, word.Zone) || word.Print.Matches(before, 0, 0)).ToList();
            times.Measure("drawing", () =>
            {
                renderer.Draw(steady);
                return true;
            });
            return (
                new Reading(settings, steady, image, image.Bounds, content.Bounds, scene.Report)
                {
                    Unsteady = [.. words.Except(steady).Select(word => word.Area)],
                    LeftOut = content.LeftOut,
                    Start = scene.DescribeStart(),
                    Caret = caret,
                    Known = known,
                },
                TextSearchOutcome.Found);

            bool IsKnown(string text, PixelRect place)
            {
                var count = NativeMethods.GetBounds(Window) is { } corner
                    ? PlaceCheck.CountKnown(
                        text, place.Offset(-corner.Left, -corner.Top), Volatile.Read(ref _words), settings.Emphasis)
                    : 0;
                known += count;
                return count > 0;
            }

            bool IsOutdated(IReadOnlyList<(string Text, PixelRect Bounds)> lines)
            {
                if (_clock.Elapsed - begin > CatchUpTime || NativeMethods.GetBounds(Window) is not { } corner
                    || !PlaceCheck.IsOutdated(
                        [.. lines.Select(line => (line.Text, line.Bounds.Offset(-corner.Left, -corner.Top)))], Volatile.Read(ref _words)))
                {
                    return false;
                }

                Thread.Sleep(CatchUpInterval);
                return true;
            }
        }
#pragma warning disable CA1031 // Errors come from code of other programs and can be of any kind.
        catch (Exception e) when (e is not OperationCanceledException)
#pragma warning restore CA1031
        {
            // Deliberately not logged: messages could contain text from the screen.
            _page = null;
            return (null, TextSearchOutcome.Failed);
        }
    }

    /// <summary>Finds the text in a picture, for windows that do not share it.</summary>
    /// <param name="settings">Length and weight.</param>
    /// <param name="area">The only part with something new; empty for all of the window.</param>
    /// <param name="times">For the report.</param>
    private async Task<Reading?> RecognizeAsync(AppSettings settings, PixelRect area, RequestTimes times)
    {
        var covered = FindCovered();
        var picture = await _eye.RunAsync(
            () => NativeMethods.IsKeptOutOfPictures(Window) && !NativeMethods.IsOwn(Window)
                ? null
                : Guard(() => times.Measure("picture", () => ScreenCapture.TakeWindow(Window))),
            _isFront);
        if (picture is null || NativeMethods.GetBounds(Window) is not { } bounds)
        {
            return null;
        }

        // Without title bar and borders.
        var content = NativeMethods.GetContentBounds(Window).Offset(-bounds.Left, -bounds.Top).Intersect(picture.Bounds);
        if (content.IsEmpty)
        {
            return null;
        }

        // Whole lines, or words would be cut.
        var isPart = !area.IsEmpty && area.Height < picture.Height * 0.6;
        var part = isPart
            ? content.Intersect(new PixelRect(0, area.Top - LineMargin, picture.Width, area.Height + (2 * LineMargin)))
            : content;
        area = isPart ? area : picture.Bounds;
        if (part.IsEmpty)
        {
            return new Reading(settings, [], picture, area, content, null);
        }

        try
        {
            var budget = new ReadBudget(RecognitionLimit, () => _clock.Elapsed, _closing.Token);
            var scene = await _recognition.RecognizeAsync(picture.Crop(part), covered, settings, budget, times, _isFront);
            return scene is null ? null : new Reading(settings, scene.Words, picture, area, content, scene.Report);
        }
#pragma warning disable CA1031 // Errors come from Windows and can be of any kind. Without the text, nothing is emphasised.
        catch (Exception e) when (e is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    /// <summary>Runs a request; the default value if it fails.</summary>
    private static T? Guard<T>(Func<T?> request)
    {
        try
        {
            return request();
        }
#pragma warning disable CA1031 // Without a picture, everything stays as it is until the next one.
        catch (Exception e) when (e is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return default;
        }
    }

    /// <param name="Settings">With which the words were drawn.</param>
    /// <param name="Words">The words with their places in the picture.</param>
    /// <param name="Picture">The whole window at that time.</param>
    /// <param name="Area">The part that was read.</param>
    /// <param name="Readable">The part of the window that can have text.</param>
    /// <param name="Report">How many words were found.</param>
    private sealed record Reading(
        AppSettings Settings,
        IReadOnlyList<ShownWord> Words,
        ScreenImage Picture,
        PixelRect Area,
        PixelRect Readable,
        LayoutReport? Report)
    {
        /// <summary>Where the picture has changed while the program was asked.</summary>
        public IReadOnlyList<PixelRect> Unsteady { get; init; } = [];

        public IReadOnlyList<string> LeftOut { get; init; } = [];

        public string Start { get; init; } = string.Empty;

        public PixelRect Caret { get; init; }

        /// <summary>Words in lines that were emphasised already and therefore not read again.</summary>
        public int Known { get; init; }

        /// <summary>Whether it came at a bad moment, so that it is good for what was found, but not for the rest.</summary>
        public bool IsRepeated { get; init; }

        public override string ToString() => $"{nameof(Reading)} ({Words.Count} words)";
    }

    private sealed record LookResult(
        IReadOnlyList<ShownWord> Words,
        ScreenImage Picture,
        UnreadContent Unread,
        int Moved,
        int Gone,
        int Back,
        bool HasChanged,
        TimeSpan Waited,
        long Taken)
    {
        public override string ToString() => $"{nameof(LookResult)} ({Words.Count} words)";
    }
}
