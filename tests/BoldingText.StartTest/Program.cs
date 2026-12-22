using System.IO;
using BoldingText.StartTest;

// Starts the built app on a real desktop, switches the overlay off and on, compares pictures and closes the app.
// Exit codes: 0 = passed, 1 = failed, 2 = time limit reached, 64 = wrong arguments.

const string statusActive = "The overlay is active.";
const string statusOff = "The overlay is off.";

// Share of pixels in the text area. Emphasis changes several percent; a blinking cursor stays far below.
const double clearChange = 0.005;

var totalLimit = TimeSpan.FromSeconds(120);
var stepLimit = TimeSpan.FromSeconds(15);

if (args.Length != 2 || !File.Exists(args[0]))
{
    Console.Error.WriteLine("Usage: BoldingText.StartTest <path of BoldingText.exe> <output folder>");
    return 64;
}

var output = Directory.CreateDirectory(args[1]).FullName;
var log = new Log(Path.Combine(output, "start-test.log"));

AppDriver? running = null;

// Requests to a hanging app can block for long, so the limit does not depend on the main thread.
using var watchdog = new Timer(
    _ =>
    {
        log.Write($"FAILED: The time limit of {totalLimit.TotalSeconds:0} s was reached.");
        running?.Kill();
        Environment.Exit(2);
    },
    null,
    totalLimit,
    Timeout.InfiniteTimeSpan);

try
{
    NativeMethods.UsePhysicalPixels();
    var screen = NativeMethods.ScreenSize;
    log.Write($"{Environment.OSVersion}, screen {screen.Width} x {screen.Height}, interactive: {Environment.UserInteractive}");

    var app = new AppDriver(Path.GetFullPath(args[0]), output, log);
    running = app;

    // A cold start of the self-contained app can take a while.
    app.WaitForWindow(TimeSpan.FromSeconds(40));
    app.MoveToFront();

    // The app switches the overlay on by itself when it starts.
    app.WaitForStatus(statusActive, stepLimit);
    app.StayAlive(TimeSpan.FromSeconds(3));
    app.WaitForStatus(statusActive, stepLimit);
    app.CheckOverlayWindow();
    log.Write("OK: the overlay lies on the text and lets clicks through.");
    var with = app.TakePicture("1-with-overlay", stepLimit);

    // Ctrl+Shift+F9
    NativeMethods.PressKeys(0x11, 0x10, 0x78);
    app.WaitForStatus(statusOff, stepLimit);
    var without = app.TakePicture("2-without-overlay", stepLimit, area => area.DifferenceTo(with) >= clearChange);
    log.Write(FormattableString.Invariant(
        $"With and without overlay differ in {without.DifferenceTo(with):P2} of the pixels; ink {with.Ink():P2} and {without.Ink():P2}."));
    if (with.Ink() <= without.Ink())
    {
        throw new StartTestException("The text with overlay is not bolder than the text without.");
    }

    app.ClickEnabledBox();
    app.WaitForStatus(statusActive, stepLimit);
    app.TakePicture("3-with-overlay-again", stepLimit, area =>
        area.DifferenceTo(without) >= clearChange && area.DifferenceTo(with) < clearChange);

    app.CloseAndCheckExit(stepLimit);
    log.Write("OK: the app closed with exit code 0.");
    log.Write("PASSED");
    return 0;
}
#pragma warning disable CA1031 // Whatever goes wrong, the test has failed and the app must not stay behind.
catch (Exception e)
#pragma warning restore CA1031
{
    log.Write($"FAILED: {(e is StartTestException ? e.Message : e.ToString())}");
    running?.RecordFailure();
    return 1;
}
finally
{
    running?.Dispose();
}
