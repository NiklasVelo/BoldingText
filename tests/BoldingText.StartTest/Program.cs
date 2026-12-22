using System.IO;
using System.Text;
using System.Windows.Automation;
using System.Windows.Controls;
using BoldingText.StartTest;
using static BoldingText.StartTest.NativeMethods;

// Starts the built app on a real desktop and uses it from outside: on its own window, on Notepad and on Edge. Every
// part runs even if an earlier one failed, and the test passes only if all of them do. Nothing is skipped silently: a
// missing program is a failure that starts with "GAP".
// With "--annotate", it sums up the log of such a run as annotations for GitHub instead. That is a separate step, so
// that it also works after a crash.
// The settings of the app are set aside before and put back afterwards.
// Exit codes: 0 = passed, 1 = failed, 2 = time limit reached, 64 = wrong arguments.

const string statusActive = "The overlay is active.";
const string statusOff = "The overlay is off.";

// Share of pixels in the text area. Emphasis changes several percent; a blinking cursor stays far below.
const double clearChange = 0.005;

var totalLimit = TimeSpan.FromMinutes(12);
var stepLimit = TimeSpan.FromSeconds(15);

string[] partNames = ["test window", "settings", "messages", "text recognition", "silent window", "notepad", "edge", "closing"];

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

if (args.Length != 2 || !File.Exists(args[0]))
{
    Console.Error.WriteLine("Usage: BoldingText.StartTest <path of BoldingText.exe> <output folder>");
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
    app.WaitForWindow(TimeSpan.FromSeconds(40));

    Part(
        "test window",
        () =>
        {
            try
            {
                TestOwnWindow(app);
            }
            finally
            {
                // All other parts work with windows in the same place. They could not get above this one.
                app.ReleaseFromFront();
            }
        },
        app.RecordFailure);
    Part("settings", () => TestSettings(app), app.RecordFailure);
    Part("messages", () => TestMessages(app), app.RecordFailure);
    Part(
        "text recognition",
        () =>
        {
            try
            {
                new RecognitionTest(app, output, log).Run();
            }
            finally
            {
                app.LiftRegion();
                app.SetEffect(false);
            }
        },
        app.RecordFailure);
    Part(
        "silent window",
        () =>
        {
            try
            {
                new RecognitionTest(app, output, log).RunSilent();
            }
            finally
            {
                app.LiftRegion();
                app.SetEffect(false);
            }
        },
        app.RecordFailure);
    TestProgram(app, "notepad", () => TargetProgram.StartNotepad(TestPage.WriteTextFile(work), log), TestNotepad);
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

void TestOwnWindow(AppDriver app)
{
    app.MoveToFront();

    // The app switches the overlay on by itself when it starts.
    app.WaitForStatus(statusActive, stepLimit);
    app.StayAlive(TimeSpan.FromSeconds(3));
    app.WaitForStatus(statusActive, stepLimit);
    app.CheckOverlayWindow();
    log.Write("OK: the overlay lies on the text and lets clicks through.");

    // The shortcut works on the window in front.
    app.Activate();
    var with = app.TakePicture("1-with-overlay", stepLimit);

    // Ctrl+Shift+F9
    PressKeys(0x11, 0x10, 0x78);
    app.WaitForStatus(statusOff, stepLimit);
    var without = app.TakePicture("2-without-overlay", stepLimit, area => area.DifferenceTo(with) >= clearChange);
    log.Write(FormattableString.Invariant(
        $"Measured: with and without overlay differ in {without.DifferenceTo(with):P2} of the pixels; ink {with.Ink():P2} and {without.Ink():P2}."));
    if (with.Ink() <= without.Ink())
    {
        throw new StartTestException(
            $"The text with overlay is not bolder than without. Actual: {PageTest.DescribeInk(with, without)}.");
    }

    app.ClickEnabledBox();
    app.WaitForStatus(statusActive, stepLimit);
    app.TakePicture("3-with-overlay-again", stepLimit, area =>
        area.DifferenceTo(without) >= clearChange && area.DifferenceTo(with) < clearChange);

    // Off again, so that everything seen later comes from the overlay on the other program.
    app.ClickEnabledBox();
    app.WaitForStatus(statusOff, stepLimit);
}

// Without another program: a shortcut that is taken, one that is free, and the file.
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

    Raise(app.Window);
    app.Activate();
    PressKeys(0x11, 0x10, 0x78);
    app.WaitForStatus(statusActive, stepLimit);

    app.ChooseShortcutKey("F7");
    app.WaitUntil(
        "the new shortcut is in the settings file",
        stepLimit,
        () => File.ReadAllText(settingsPath).Contains("\"Ctrl+Shift+F7\"", StringComparison.Ordinal),
        () => $"the message is \"{app.SettingsMessage}\", the key {app.ShortcutKey}");
    Raise(app.Window);
    app.Activate();
    PressKeys(0x11, 0x10, 0x76);
    app.WaitForStatus(statusOff, stepLimit);
    app.ChooseShortcutKey("F9");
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

void TestMessages(AppDriver app)
{
    ExpectMessage(app, "password", "Only a password field was found here.", () => new PasswordBox { Password = TestPage.Secret });
    ExpectMessage(app, "no-text", "No readable text found in this window.", () => new Button { Content = "A window without text" });
    ExpectMessage(app, "silent", "This window does not say what it shows", () => new SilentText(TestPage.ShortText, 16, 400, 120));
}

void ExpectMessage(AppDriver app, string name, string message, Func<System.Windows.UIElement> createContent)
{
    using var window = new OwnWindow("Window for the start test", createContent);
    Raise(window.Handle);
    var bounds = GetBounds(window.Handle);
    Click(bounds.Left + 200, bounds.Bottom - 40);
    app.WaitUntil("the small window is active", TimeSpan.FromSeconds(5), () => GetForegroundWindow() == window.Handle, AppDriver.DescribeFront);

    PressKeys(0x11, 0x10, 0x78);
    app.WaitForPageStatus(message, stepLimit);
    app.WaitUntil("the message is shown on the screen", TimeSpan.FromSeconds(4), () =>
        AppDriver.FindNotice().StartsWith(message, StringComparison.Ordinal),
        app.DescribePageStatus);
    AppDriver.Save(Capture(bounds), Path.Combine(output, $"message-{name}.png"));
    if (GetForegroundWindow() != window.Handle)
    {
        throw new StartTestException($"The message took the focus. Actual: {AppDriver.DescribeFront()}.");
    }

    app.WaitUntil("no overlay is left", stepLimit, () => app.FindPageOverlay() == 0);

    // Until then it lies above everything, also above the windows of the next part.
    app.WaitUntil("the message goes away by itself", TimeSpan.FromSeconds(8), () => AppDriver.FindNotice().Length == 0);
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

void TestEdge(PageTest test, TargetProgram edge) => test.Run(
    () => PageTest.ToRect(edge.Find("plain"), "first paragraph"),
    TestPage.WebPageColors,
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

        var secret = Both("secret");
        Check(
            "the password field stays as it is, without a different pixel",
            secret.With.DifferenceTo(secret.Without) == 0,
            PageTest.DescribeInk(secret.With, secret.Without));

        // Never the value of the field, only whether it is one.
        var isPassword = edge.Find("secret")!.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, true);
        Check("the page has a password field", isPassword is true, isPassword is bool answer ? $"{answer}" : "no answer");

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
