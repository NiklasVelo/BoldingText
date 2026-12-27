using System.Diagnostics;
using System.IO;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using Microsoft.Win32;
using static BoldingText.StartTest.NativeMethods;

namespace BoldingText.StartTest;

/// <summary>Another program with a window full of text.</summary>
internal sealed class TargetProgram : IDisposable
{
    private readonly Process _process;
    private readonly Log _log;
    private AutomationElement? _text;
    private bool _factsLogged;
    private bool _rangesMeasured;

    private TargetProgram(Process process, nint window, Log log) => (_process, Window, _log) = (process, window, log);

    public nint Window { get; }

    /// <summary>
    /// Steps of the mouse wheel that scroll by less than half of the text in the window of the test. Notepad moves by three
    /// lines with each, Edge by a share of its window: two steps would push nearly every line out of view.
    /// </summary>
    public int WheelSteps { get; private init; } = 2;

    /// <summary>
    /// The part of the window that shows the text, without scroll bars. Not asked before <see cref="LogTextFacts"/>.
    /// </summary>
    public NativeRect GetContentBounds()
    {
        const int scrollBar = 24;
        var window = GetVisibleBounds(Window);
        var text = PageTest.ToRect(_text, "text element");

        // A program may tell the place of the whole text and not only of what is in view.
        return new NativeRect(
            Math.Max(text.Left, window.Left),
            text.Top > window.Top ? text.Top : window.Top + 110,
            Math.Min(text.Right, window.Right) - scrollBar,
            Math.Min(text.Bottom, window.Bottom) - scrollBar);
    }

    /// <summary>Processor time of the process that owns the window.</summary>
    public TimeSpan ProcessorTime
    {
        get
        {
            using var owner = Process.GetProcessById(GetProcess(Window));
            return owner.TotalProcessorTime;
        }
    }

    /// <param name="file">The text file to open.</param>
    /// <param name="copy">Another Notepad than the one of Windows; null for that one.</param>
    /// <param name="log">For the version.</param>
    public static TargetProgram StartNotepad(string file, string? copy, Log log)
    {
        var path = copy ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe");
        return File.Exists(path)
            ? Start(new ProcessStartInfo(path) { ArgumentList = { file } }, "Notepad", Path.GetFileNameWithoutExtension(file), log)
            : throw new StartTestException("GAP: this computer has no Notepad, so nothing was tested with it.");
    }

    public static TargetProgram StartEdge(string file, string profile, Log log)
    {
        var path = Registry.GetValue(
            @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe", null, null) as string;
        if (path is null || !File.Exists(path))
        {
            throw new StartTestException("GAP: this computer has no Edge, so nothing was tested with it.");
        }

        // Its own empty profile, no welcome pages, and no way into the network. Deliberately without the switch that
        // turns on accessibility: people do not use it either.
        return Start(
            new ProcessStartInfo(path)
            {
                ArgumentList =
                {
                    "--user-data-dir=" + profile,
                    "--no-first-run",
                    "--no-default-browser-check",
                    "--disable-sync",
                    "--disable-background-networking",
                    "--disable-component-update",
                    "--host-resolver-rules=MAP * ~NOTFOUND",
                    "--new-window",
                    new Uri(file).AbsoluteUri,
                },
            },
            "Chrome_WidgetWin_1",
            "The harbour",
            log,
            wheelSteps: 1);
    }

    /// <summary>
    /// Finds an element of the test page. Uses the raw view: paragraphs are missing in the control view, which is the
    /// default.
    /// </summary>
    public AutomationElement? Find(string automationId)
    {
        var request = new CacheRequest { TreeFilter = Automation.RawViewCondition };
        using (request.Activate())
        {
            return AutomationElement.FromHandle(Window).FindFirst(
                TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, automationId));
        }
    }

    /// <summary>
    /// Records how the program describes its window and its text, once. Holds no text. Uses only requests that change
    /// neither focus nor selection.
    /// </summary>
    public void LogTextFacts()
    {
        if (_factsLogged)
        {
            return;
        }

        _factsLogged = true;
        Measure($"target window: {AppDriver.Describe(Window)}, {GetDpi(Window)} DPI");
        var clock = Stopwatch.StartNew();
        var root = AutomationElement.FromHandle(Window);
        var hasText = new PropertyCondition(AutomationElement.IsTextPatternAvailableProperty, true);
        var element = root.FindFirst(
            TreeScope.Descendants,
            new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document), hasText));
        var found = clock.ElapsedMilliseconds;
        if (element is null)
        {
            var others = root.FindAll(TreeScope.Descendants, hasText).Cast<AutomationElement>().Take(5).Select(Describe);
            Measure($"no document with text found in {found} ms. Other elements with text: {string.Join(" | ", others)}");
            return;
        }

        Measure($"text element, found in {found} ms: {Describe(element)}");
        _text = element;
        var pattern = (TextPattern)element.GetCurrentPattern(TextPattern.Pattern);
        if (element.Current.FrameworkId == "Chrome")
        {
            // Not through the visible ranges, see MeasureVisibleRanges.
            foreach (var id in new[] { "plain", "serif", "dark" })
            {
                if (Find(id) is not { } part)
                {
                    Measure($"element \"{id}\" not found");
                }
                else
                {
                    clock.Restart();
                    var range = pattern.RangeFromChild(part);
                    var places = range.GetBoundingRectangles();
                    var time = clock.ElapsedMilliseconds;
                    Measure($"element \"{id}\", {places.Length} rectangles in {time} ms: {DescribeLook(range)}");
                }
            }
        }
        else if (pattern.GetVisibleRanges() is [var first, ..])
        {
            Measure($"first visible range, {first.GetBoundingRectangles().Length} rectangles: {DescribeLook(first)}");
        }
    }

    /// <summary>
    /// Measures twice, once, how long the program takes to list its visible ranges. The app does not ask Chromium for
    /// them, because the whole browser stands still meanwhile; the times show whether that is still true.
    /// </summary>
    public void MeasureVisibleRanges()
    {
        if (_rangesMeasured || _text is null)
        {
            return;
        }

        _rangesMeasured = true;
        var pattern = (TextPattern)_text.GetCurrentPattern(TextPattern.Pattern);
        for (var call = 1; call <= 2; call++)
        {
            var clock = Stopwatch.StartNew();
            var count = pattern.GetVisibleRanges().Length;
            Measure($"GetVisibleRanges, call {call}: {count} ranges in {clock.ElapsedMilliseconds} ms");
        }
    }

    /// <summary>
    /// How far the text is scrolled. Not asked before <see cref="LogTextFacts"/>: the app has to be the first program
    /// that wakes up the accessibility of a browser, as it is for people.
    /// </summary>
    public string DescribeScrolling()
    {
        if (_text is null)
        {
            return "scrolling not asked yet";
        }

        try
        {
            return _text.TryGetCurrentPattern(ScrollPattern.Pattern, out var pattern)
                ? FormattableString.Invariant($"scrolled to {((ScrollPattern)pattern).Current.VerticalScrollPercent:0.00} %")
                : "scrolling unknown";
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException)
        {
            return $"scrolling unknown ({e.GetType().Name})";
        }
    }

    private static string Describe(AutomationElement element)
    {
        var facts = element.Current;
        return $"type {facts.ControlType.ProgrammaticName}, class \"{facts.ClassName}\", framework \"{facts.FrameworkId}\", "
            + $"off screen {facts.IsOffscreen}, at {facts.BoundingRectangle}";
    }

    private static string DescribeLook(TextPatternRange range)
    {
        return $"font {Get(TextPattern.FontNameAttribute)}, size {Get(TextPattern.FontSizeAttribute)} pt, "
            + $"weight {Get(TextPattern.FontWeightAttribute)}, colour {Get(TextPattern.ForegroundColorAttribute)}, "
            + $"italic {Get(TextPattern.IsItalicAttribute)}, underline {Get(TextPattern.UnderlineStyleAttribute)}";

        string Get(AutomationTextAttribute attribute)
        {
            var value = range.GetAttributeValue(attribute);
            return value == TextPattern.MixedAttributeValue ? "mixed"
                : value == AutomationElement.NotSupported ? "unknown"
                : value is int color && attribute == TextPattern.ForegroundColorAttribute
                    ? FormattableString.Invariant($"#{color & 0xFF:X2}{(color >> 8) & 0xFF:X2}{(color >> 16) & 0xFF:X2}")
                    : FormattableString.Invariant($"{value}");
        }
    }

    private void Measure(string message) => _log.Write($"Measured: {message}.");

    public void Dispose()
    {
        try
        {
            if (IsWindow(Window))
            {
                NativeMethods.Close(Window);
                Thread.Sleep(500);
            }

            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                _process.WaitForExit(TimeSpan.FromSeconds(5));
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException)
        {
            _log.Write("The program could not be ended: " + e.Message);
        }

        _process.Dispose();
    }

    /// <summary>
    /// Starts a program and waits for its window. The window can belong to another process than the one started, so it
    /// is recognised by class and title.
    /// </summary>
    private static TargetProgram Start(ProcessStartInfo info, string windowClass, string title, Log log, int wheelSteps = 2)
    {
        info.UseShellExecute = false;
        var before = GetVisibleWindows();
        var process = Process.Start(info) ?? throw new StartTestException("The program did not start.");
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(40))
        {
            var window = GetVisibleWindows().Except(before).FirstOrDefault(candidate =>
                GetClass(candidate) == windowClass && GetTitle(candidate).Contains(title, StringComparison.Ordinal));
            if (window != 0)
            {
                log.Write($"OK: {Path.GetFileName(info.FileName)} {FileVersionInfo.GetVersionInfo(info.FileName).ProductVersion} shows its window.");
                return new TargetProgram(process, window, log) { WheelSteps = wheelSteps };
            }

            Thread.Sleep(200);
        }

        var others = GetVisibleWindows().Except(before).Take(5).Select(AppDriver.Describe);
        var message = $"{Path.GetFileName(info.FileName)} showed no window of the class {windowClass} with the title of the test page "
            + $"in 40 s. Actual: its process {(process.HasExited ? $"ended with exit code {process.ExitCode}" : "is running")}; "
            + $"new windows: {string.Join(" | ", others)}.";
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
        }

        process.Dispose();
        throw new StartTestException(message);
    }
}
