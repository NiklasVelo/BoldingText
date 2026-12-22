using System.Diagnostics;
using System.IO;
using System.Windows.Automation;
using Microsoft.Win32;
using static BoldingText.StartTest.NativeMethods;

namespace BoldingText.StartTest;

/// <summary>Another program with a window full of text.</summary>
internal sealed class TargetProgram : IDisposable
{
    private readonly Process _process;
    private readonly Log _log;

    private TargetProgram(Process process, nint window, Log log) => (_process, Window, _log) = (process, window, log);

    public nint Window { get; }

    public static TargetProgram StartNotepad(string file, Log log)
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe");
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
            log);
    }

    public AutomationElement? Find(string automationId) => AutomationElement.FromHandle(Window).FindFirst(
        TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, automationId));

    /// <summary>
    /// Records how the program describes its text. Holds no text. Uses only requests that change neither focus nor
    /// selection.
    /// </summary>
    public void LogTextFacts()
    {
        var clock = Stopwatch.StartNew();
        var element = AutomationElement.FromHandle(Window).FindFirst(
            TreeScope.Descendants,
            new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document),
                new PropertyCondition(AutomationElement.IsTextPatternAvailableProperty, true)));
        if (element is null)
        {
            _log.Write("Facts: no document with text found.");
            return;
        }

        var found = clock.ElapsedMilliseconds;
        var pattern = (TextPattern)element.GetCurrentPattern(TextPattern.Pattern);
        clock.Restart();
        var ranges = pattern.GetVisibleRanges();
        var listed = clock.ElapsedMilliseconds;
        clock.Restart();
        var rectangles = ranges.Select(range => range.GetBoundingRectangles()).ToList();
        var located = clock.ElapsedMilliseconds;
        var password = element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, true);
        _log.Write(
            $"Facts: class {element.Current.ClassName}, framework {element.Current.FrameworkId}, "
            + $"password {(password is bool answer ? answer : "unknown")}, bounds {element.Current.BoundingRectangle}.");
        _log.Write(
            $"Facts: element found in {found} ms; {ranges.Length} visible ranges in {listed} ms, "
            + $"their {rectangles.Sum(list => list.Length)} rectangles in {located} ms.");
        foreach (var i in new[] { 0, 1, ranges.Length / 2 }.Where(i => i < ranges.Length).Distinct())
        {
            var range = ranges[i];
            string Attribute(AutomationTextAttribute attribute)
            {
                var value = range.GetAttributeValue(attribute);
                return value == TextPattern.MixedAttributeValue ? "mixed"
                    : value == AutomationElement.NotSupported ? "unknown"
                    : FormattableString.Invariant($"{value}");
            }

            _log.Write(
                $"Facts: range {i}: first rectangle {rectangles[i].FirstOrDefault()}, font {Attribute(TextPattern.FontNameAttribute)}, "
                + $"size {Attribute(TextPattern.FontSizeAttribute)}, weight {Attribute(TextPattern.FontWeightAttribute)}, "
                + $"colour {Attribute(TextPattern.ForegroundColorAttribute)}, underline {Attribute(TextPattern.UnderlineStyleAttribute)}.");
        }
    }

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
    private static TargetProgram Start(ProcessStartInfo info, string windowClass, string title, Log log)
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
                return new TargetProgram(process, window, log);
            }

            Thread.Sleep(200);
        }

        process.Kill(entireProcessTree: true);
        process.Dispose();
        throw new StartTestException($"{Path.GetFileName(info.FileName)} showed no window of the class {windowClass}.");
    }
}
