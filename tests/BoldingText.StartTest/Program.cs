using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Automation;
using System.Windows.Controls;
using BoldingText.StartTest;
using static BoldingText.StartTest.NativeMethods;

// Starts the built app on a real desktop and uses it from outside: on windows of its own, on Notepad and on Edge. Every
// part runs even if an earlier one failed, and the test passes only if all of them do. Nothing is skipped silently: a
// missing program is a failure that starts with "GAP".
// With "--annotate", it sums up the log of such a run as annotations for GitHub instead. That is a separate step, so
// that it also works after a crash.
// On a computer that somebody uses, the third argument has to name a copy of the classic Notepad outside of the Windows
// folder. Otherwise Windows starts its new Notepad, which opens the unsaved texts of that person again.
// The settings of the app are set aside before and put back afterwards.
// Exit codes: 0 = passed, 1 = failed, 2 = time limit reached, 64 = wrong arguments.

const string statusOff = "Off.";

// Share of pixels in the text area. Emphasis changes several percent; a blinking cursor stays far below.
const double clearChange = 0.005;

var totalLimit = TimeSpan.FromMinutes(12);
var stepLimit = TimeSpan.FromSeconds(15);

string[] partNames = ["settings", "several windows", "screenshots", "text recognition", "moving picture", "notepad", "edge", "closing"];

if (args is ["--annotate", var folder])
{
    var logFile = Path.Combine(folder, "start-test.log");
    Console.OutputEncoding = new UTF8Encoding(false);
    foreach (var annotation in LogReport.Summarize(File.Exists(logFile) ? File.ReadAllLines(logFile) : [], partNames))
    {
        Console.WriteLine(annotation);
    }

    return 0;
}

if (args.Length is not (2 or 3) || !File.Exists(args[0]) || (args.Length == 3 && !File.Exists(args[2])))
{
    Console.Error.WriteLine("Usage: BoldingText.StartTest <path of BoldingText.exe> <output folder> [<path of notepad.exe>]");
    Console.Error.WriteLine("   or: BoldingText.StartTest --annotate <output folder of an earlier run>");
    return 64;
}

var output = Directory.CreateDirectory(args[1]).FullName;
var logPath = Path.Combine(output, "start-test.log");
File.Delete(logPath); // Of an earlier run.
var log = new Log(logPath);
var work = Directory.CreateTempSubdirectory("BoldingText-start-test-").FullName;
var failed = new List<string>();
var notRun = new List<string>();

// The app begins with a broken settings file and has to use the default values.
var settingsPath = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BoldingText", "settings.json");
var savedSettings = File.Exists(settingsPath) ? File.ReadAllBytes(settingsPath) : null;
Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!);
File.WriteAllText(settingsPath, "{ broken");

AppDriver? running = null;
TargetProgram? other = null;

// Requests to a hanging app can block for long, so the limit does not depend on the main thread.
using var watchdog = new Timer(
    _ =>
    {
        log.Write($"FAILED: The whole test has a time limit. Expected: done within {totalLimit.TotalMinutes:0} minutes. Actual: still in this part.");
        log.Write(LogReport.End("time limit"));
        running?.Kill();
        other?.Dispose();
        RestoreSettings();
        Environment.Exit(2);
    },
    null,
    totalLimit,
    Timeout.InfiniteTimeSpan);

try
{
    UsePhysicalPixels();
    var screen = ScreenSize;
    log.Write($"{Environment.OSVersion}, screen {screen.Width} x {screen.Height}, interactive: {Environment.UserInteractive}");

    var app = new AppDriver(Path.GetFullPath(args[0]), output, log);
    running = app;

    // A cold start of the self-contained app can take a while. Without the window, there is nothing else to test.
    app.WaitForSettings(TimeSpan.FromSeconds(40));

    // Otherwise, no picture of this test could show what the app draws.
    app.ShowInScreenshots(true);
    Part("settings", () => TestSettings(app), app.RecordFailure);
    Part("several windows", () => SwitchOffAfter(app, () => TestSeveralWindows(app)), app.RecordFailure);
    Part("screenshots", () => SwitchOffAfter(app, () => TestScreenshots(app)), app.RecordFailure);
    Part(
        "text recognition",
        () => SwitchOffAfter(app, () => new RecognitionTest(app, output, log).Run()),
        app.RecordFailure);
    Part(
        "moving picture",
        () => SwitchOffAfter(app, () => new RecognitionTest(app, output, log).RunMoving()),
        app.RecordFailure);
    TestProgram(app, "notepad", () => TargetProgram.StartNotepad(TestPage.WriteTextFile(work), args.ElementAtOrDefault(2), log), TestNotepad);
    TestProgram(app, "edge", () => TargetProgram.StartEdge(TestPage.WriteWebPage(work), Path.Combine(work, "profile"), log), TestEdge);
    Part("closing", () =>
    {
        app.CloseSettingsAndStartAgain();
        app.QuitAndCheckExit(stepLimit);
        log.Write("OK: the app closed with exit code 0.");
    });
}
#pragma warning disable CA1031 // Whatever goes wrong, the test has failed and the app must not stay behind.
catch (Exception e)
#pragma warning restore CA1031
{
    log.Write($"FAILED: {StartTestException.Describe(e)}");
    running?.RecordFailure();
    failed.Add("start");
}
finally
{
    running?.Dispose();
    RestoreSettings();
    TryDelete(work);
}

log.Write(LogReport.End(failed.Count == 0
    ? LogReport.Passed + (notRun.Count == 0 ? string.Empty : ", but not run: " + string.Join(", ", notRun))
    : LogReport.Failed + " in " + string.Join(", ", failed)));
return failed.Count == 0 ? 0 : 1;

void Part(string name, Action test, Action? recordFailure = null)
{
    log.Write(LogReport.Header(name));
    var result = LogReport.Passed;
    try
    {
        test();
        if (failed.Contains(name))
        {
            // A single check failed, but the part could go on.
            result = LogReport.Failed;
            recordFailure?.Invoke();
        }
    }
    catch (StartTestException e) when (e.Message.StartsWith(LogReport.NotRun, StringComparison.Ordinal) && !failed.Contains(name))
    {
        // This computer lacks something the app can do without. Neither passed nor failed.
        notRun.Add(name);
        result = LogReport.NotRun;
        log.Write(e.Message);
    }
#pragma warning disable CA1031 // The other parts should still run.
    catch (Exception e)
#pragma warning restore CA1031
    {
        if (!failed.Contains(name))
        {
            failed.Add(name);
        }

        result = e is StartTestException && e.Message.StartsWith(LogReport.Gap, StringComparison.Ordinal)
            ? LogReport.Gap
            : LogReport.Failed;
        log.Write($"FAILED: {StartTestException.Describe(e)}");
        recordFailure?.Invoke();
    }

    log.Write(LogReport.Result(result));
}

void TestProgram(AppDriver app, string name, Func<TargetProgram> start, Action<PageTest, TargetProgram> test)
{
    PageTest? page = null;
    Part(
        name,
        () =>
        {
            other = start();
            page = new PageTest(name, app, other, output, log);
            test(page, other);
            page.CheckClose();
            if (page.HasFailed && !failed.Contains(name))
            {
                failed.Add(name);
            }
        },
        () => page?.RecordFailure());

    // It stays on when a window closes and would otherwise move on to the next program.
    try
    {
        app.SetEffect(false);
    }
#pragma warning disable CA1031 // The part itself is over; the next one will show whether this matters.
    catch (Exception e)
#pragma warning restore CA1031
    {
        log.Write($"The emphasis could not be switched off after {name}: {e.Message}");
    }

    other?.Dispose();
    other = null;
}

// It is on for all windows, so it would go on into the next part.
void SwitchOffAfter(AppDriver app, Action test)
{
    try
    {
        test();
    }
    finally
    {
        app.SetEffect(false);
    }
}

// A shortcut that is taken, one that is free, the file, and the sample text.
void TestSettings(AppDriver app)
{
    const int id = 1;
    const uint controlShift = 0x0002 | 0x0004;
    if (!RegisterHotKey(0, id, controlShift, 0x77))
    {
        throw new StartTestException("The test could not take Ctrl+Shift+F8 for itself.");
    }

    try
    {
        app.ChooseShortcutKey("F8");
        app.WaitUntil(
            "the settings say that Ctrl+Shift+F8 is taken",
            stepLimit,
            () => app.SettingsMessage == "Ctrl+Shift+F8 is used by another program. Ctrl+Shift+F9 stays." && app.ShortcutKey == "F9",
            () => $"the message is \"{app.SettingsMessage}\", the key {app.ShortcutKey}");
    }
    finally
    {
        UnregisterHotKey(0, id);
    }

    // The sample text is emphasised like any other window.
    var sample = app.OpenSample();
    SetBounds(sample, 20, 20, 820, 600);
    Raise(sample);
    Click(200, 34);
    MovePointer(ScreenSize.Width - 2, ScreenSize.Height / 2);
    Thread.Sleep(500);
    var without = app.Capture(GetVisibleBounds(sample));
    PressKeys(0x11, 0x10, 0x78);
    app.WaitUntil("the sample text is emphasised", stepLimit, () => IsEmphasised(sample, without), app.DescribePageStatus);
    AppDriver.Save(app.Capture(GetVisibleBounds(sample)), Path.Combine(output, "sample.png"));

    app.ChooseShortcutKey("F7");
    app.WaitUntil(
        "the new shortcut is in the settings file",
        stepLimit,
        () => File.ReadAllText(settingsPath).Contains("\"Ctrl+Shift+F7\"", StringComparison.Ordinal),
        () => $"the message is \"{app.SettingsMessage}\", the key {app.ShortcutKey}");
    PressKeys(0x11, 0x10, 0x76);
    app.WaitForPageStatus(statusOff, stepLimit);
    app.ChooseShortcutKey("F9");
    Close(sample);

    bool IsEmphasised(nint window, Picture original) =>
        app.Capture(GetVisibleBounds(window)) is var now && now.DifferenceTo(original) >= clearChange && now.Ink() > original.Ink();
}

// One shortcut for everything: two windows side by side, one that opens later, and one without text.
void TestSeveralWindows(AppDriver app)
{
    using var left = OpenText(10);
    using var right = OpenText(510);
    Raise(left.Handle);
    Raise(right.Handle);
    Activate(right);
    var (leftBefore, rightBefore) = (Take(left), Take(right));

    var clock = Stopwatch.StartNew();
    PressKeys(0x11, 0x10, 0x78);
    app.WaitUntil("the window in front is emphasised", stepLimit, () => IsBolder(right, rightBefore), app.DescribePageStatus);
    log.Write($"Measured: the window in front was emphasised {clock.ElapsedMilliseconds} ms after the shortcut.");
    app.WaitUntil("the other window is emphasised at the same time", stepLimit, () => IsBolder(left, leftBefore), app.DescribePageStatus);
    log.Write($"Measured: the other window was emphasised {clock.ElapsedMilliseconds} ms after the shortcut.");
    if (GetForegroundWindow() != right.Handle)
    {
        throw new StartTestException($"The app has brought another window to the front. Actual: {AppDriver.DescribeFront()}.");
    }

    var whole = new NativeRect(0, 0, ScreenSize.Width, ScreenSize.Height);
    AppDriver.Save(app.Capture(whole), Path.Combine(output, "several-windows.png"));

    // Going to the other window must not cost the emphasis in either.
    var (leftWith, rightWith) = (Take(left), Take(right));
    Activate(left);
    var frames = app.Film(() => whole, TimeSpan.FromSeconds(2));
    foreach (var (name, window, with, before) in new[] { ("left", left, leftWith, leftBefore), ("right", right, rightWith, rightBefore) })
    {
        var area = GetTextArea(window);
        Flicker.Check(
            $"while the user went to the left window, in the {name} one",
            [.. frames.Select(frame => (frame.Time, frame.Picture.CropScreen(area.Left, area.Top, area.Right, area.Bottom)))],
            with,
            before,
            TimeSpan.Zero,
            log,
            output,
            "several-windows-" + name);
    }

    using (var later = OpenText(260, 330))
    {
        Raise(later.Handle);
        Activate(later);

        // It shows the same text as the others. Their number says nothing: the computer can have windows of its own.
        app.WaitUntil(
            "a window that opens later is emphasised by itself",
            stepLimit,
            () => app.FindOverlay(later.Handle) != 0 && IsBolder(later, leftBefore),
            () => $"{PageTest.DescribeInk(Take(later), leftBefore)}; {app.DescribePageStatus()}");
        var others = app.PageDetails.Split('\n').Where(line => line.StartsWith("other window: ", StringComparison.Ordinal));
        log.Write($"Measured: {app.PageStatus} {string.Join("; ", others)}.");
    }

    // Without text, nothing happens: no message, and it stays on.
    using (var empty = new OwnWindow(OwnWindow.CommonTitle, () => new Border { Height = 100 }, left: 260, top: 330))
    {
        Raise(empty.Handle);
        Activate(empty);
        app.WaitForPageStatus("Emphasis is on. No text found in the window in front.", stepLimit);
        if (AppDriver.FindNotice().Length > 0)
        {
            throw new StartTestException("A message appeared because of a window without text.");
        }
    }

    Activate(left);
    app.WaitUntil("both windows are still emphasised", stepLimit, () => IsBolder(left, leftBefore) && IsBolder(right, rightBefore), app.DescribePageStatus);
    PressKeys(0x11, 0x10, 0x78);
    app.WaitForPageStatus(statusOff, stepLimit);
    app.WaitUntil(
        "both windows look as before",
        stepLimit,
        () => app.FindOverlays().Count == 0
            && Take(left).DifferenceTo(leftBefore) < clearChange && Take(right).DifferenceTo(rightBefore) < clearChange);

    OwnWindow OpenText(int x, int y = 60) => new(
        OwnWindow.CommonTitle,
        () => new TextBox { Text = TestPage.ShortText, FontSize = 18, IsReadOnly = true, AcceptsReturn = true, BorderThickness = default },
        left: x,
        top: y);

    void Activate(OwnWindow window)
    {
        var bounds = GetBounds(window.Handle);
        Click(bounds.Left + 150, bounds.Top + 14);
        MovePointer(ScreenSize.Width - 2, ScreenSize.Height - 60);
        app.WaitUntil("the window is active", TimeSpan.FromSeconds(5), () => GetForegroundWindow() == window.Handle, AppDriver.DescribeFront);
    }

    // Without the title bar, which looks different in the window in front.
    static NativeRect GetTextArea(OwnWindow window)
    {
        var bounds = GetVisibleBounds(window.Handle);
        return bounds with { Left = bounds.Left + 8, Top = bounds.Top + 40, Right = bounds.Right - 8, Bottom = bounds.Bottom - 8 };
    }

    Picture Take(OwnWindow window) => app.Capture(GetTextArea(window));

    bool IsBolder(OwnWindow window, Picture before) =>
        Take(window) is var now && now.DifferenceTo(before) >= clearChange && now.Ink() > before.Ink();
}

// As people use it: no picture of the screen shows the emphasis. This is how the app itself always sees the original.
void TestScreenshots(AppDriver app)
{
    app.ShowInScreenshots(false);
    try
    {
        using var window = new OwnWindow(
            OwnWindow.CommonTitle,
            () => new TextBox { Text = TestPage.ShortText, FontSize = 18, IsReadOnly = true, AcceptsReturn = true });
        Raise(window.Handle);
        var bounds = GetBounds(window.Handle);
        Click(bounds.Left + 150, bounds.Top + 14);
        MovePointer(ScreenSize.Width - 2, ScreenSize.Height - 60);
        Thread.Sleep(500);
        var area = GetVisibleBounds(window.Handle);
        var without = CaptureScreen(area);
        PressKeys(0x11, 0x10, 0x78);
        app.WaitUntil("words are emphasised", stepLimit, () => app.GetNumber("changes on screen") >= 20, app.DescribePageStatus);
        var overlay = app.FindOverlay(window.Handle);
        if (overlay == 0 || !IsLeftOutOfPictures(overlay))
        {
            throw new StartTestException("Windows does not leave the overlay out of pictures.");
        }

        // If the app saw its own drawing, it would take it for a change of the text, again and again.
        Thread.Sleep(1000);
        var (gone, drawn, looks) = (app.GetNumber("words gone"), app.GetNumber("changes on screen"), app.GetNumber("looks"));
        Thread.Sleep(3000);
        var difference = CaptureScreen(area).DifferenceTo(without);
        log.Write(FormattableString.Invariant(
            $"Measured: with the usual setting, a screenshot differs from the original in {difference:P2} of the pixels; in 3 s, the app looked {app.GetNumber("looks") - looks} times ({app.GetDetail("last look")}), {app.GetNumber("words gone") - gone} words went, {app.GetNumber("changes on screen") - drawn} changes on the screen."));
        if (difference >= clearChange || app.GetNumber("words gone") != gone || app.GetNumber("changes on screen") != drawn)
        {
            throw new StartTestException("Expected: the screenshot shows the original, and nothing changes while nothing happens. See the measurement.");
        }
    }
    finally
    {
        app.ShowInScreenshots(true);
    }
}

void RestoreSettings()
{
    try
    {
        if (savedSettings is null)
        {
            File.Delete(settingsPath);
        }
        else
        {
            File.WriteAllBytes(settingsPath, savedSettings);
        }
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
        log.Write("The settings could not be put back: " + e.Message);
    }
}

void TestNotepad(PageTest test, TargetProgram notepad) => test.Run(
    () =>
    {
        var text = PageTest.ToRect(
            AutomationElement.FromHandle(notepad.Window).FindFirst(
                TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document)),
            "text area");

        // Without the scroll bars.
        return text with { Right = text.Right - 24, Bottom = text.Bottom - 24 };
    },
    TestPage.TextFileColors,
    TypeIntoFirstLine(),
    () =>
    {
        // Everything below the first two lines.
        var text = PageTest.ToRect(
            AutomationElement.FromHandle(notepad.Window).FindFirst(
                TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document)),
            "text area");
        return text with { Top = text.Top + 60, Right = text.Right - 24, Bottom = text.Bottom - 24 };
    },
    () =>
    {
        // A new first line moves all others down. Saved at once, or closing would ask about it.
        PressKeys(0x11, 0x24);
        foreach (var key in "HARBOUR LIGHTS\r")
        {
            PressKeys(key);
        }

        PressKeys(0x11, 0x53);
    });

// Types ten letters, as somebody would who writes in the first line, and saves at the end.
static Action<TimeSpan> TypeIntoFirstLine()
{
    var (typed, isSaved) = (0, false);
    return time =>
    {
        if (typed == 0)
        {
            PressKeys(0x11, 0x24);
        }

        if (typed < 10 && time >= typed * TimeSpan.FromMilliseconds(200))
        {
            PressKeys("ABCDEFGHIJ"[typed++]);
        }
        else if (typed == 10 && !isSaved)
        {
            isSaved = true;
            PressKeys(0x11, 0x53);
        }
    };
}

// The page counts by itself after this key.
static Action<TimeSpan> StartCounter(TargetProgram edge)
{
    var isStarted = false;
    return _ =>
    {
        if (!isStarted)
        {
            isStarted = true;
            var place = PageTest.ToRect(edge.Find("plain"), "first paragraph");
            Click(place.Left + 5, place.Top + 5);
            PressKeys(0x43);
        }
    };
}

void TestEdge(PageTest test, TargetProgram edge) => test.Run(
    () => PageTest.ToRect(edge.Find("plain"), "first paragraph"),
    TestPage.WebPageColors,
    StartCounter(edge),
    () => PageTest.ToRect(edge.Find("plain"), "first paragraph"),
    () =>
    {
        // The page changes itself when it gets this key.
        var place = PageTest.ToRect(edge.Find("plain"), "first paragraph");
        Click(place.Left + 5, place.Top + 5);
        PressKeys(0x4E);
    },
    (without, with) =>
    {
        (Picture Without, Picture With) Both(string id)
        {
            var area = PageTest.ToRect(edge.Find(id), $"element \"{id}\"");
            return (PageTest.Part(without, area), PageTest.Part(with, area));
        }

        var serif = Both("serif");
        Check(
            "another font is emphasised: more ink and a clear difference",
            serif.With.Ink() > serif.Without.Ink() && serif.With.DifferenceTo(serif.Without) >= clearChange,
            PageTest.DescribeInk(serif.With, serif.Without));

        // On a dark background, bolder text means more light.
        var dark = Both("dark");
        Check(
            "light text on a dark background is emphasised: less ink and a clear difference",
            dark.With.Ink() < dark.Without.Ink() && dark.With.DifferenceTo(dark.Without) >= clearChange,
            PageTest.DescribeInk(dark.With, dark.Without));
        Check(
            "the dark background keeps its colour",
            dark.With.MainColor() == dark.Without.MainColor(),
            $"#{dark.With.MainColor():X6} with and #{dark.Without.MainColor():X6} without overlay");

        var gradient = Both("gradient");
        Check(
            "text on a gradient stays as it is, without a different pixel",
            gradient.With.DifferenceTo(gradient.Without) == 0,
            PageTest.DescribeInk(gradient.With, gradient.Without));

        void Check(string what, bool passed, string actual)
        {
            log.Write(passed
                ? $"OK: {what}."
                : $"FAILED: Expected: {what}. Actual: {actual}."
                    + $"\nPicture without: {without.Circumstances}\nPicture with: {with.Circumstances}");
            if (!passed && !failed.Contains("edge"))
            {
                // The remaining checks say more about the cause than stopping here would.
                failed.Add("edge");
            }
        }
    });

void TryDelete(string folder)
{
    // Edge can hold on to its files for a moment.
    for (var i = 0; i < 10; i++)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
            return;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Thread.Sleep(500);
        }
    }

    log.Write("The temporary files could not be deleted.");
}
