using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Automation;
using static BoldingText.StartTest.NativeMethods;

namespace BoldingText.StartTest;

/// <summary>Uses the overlay on another program's window, the way a person would.</summary>
internal sealed partial class PageTest(string name, AppDriver app, TargetProgram target, string outputFolder, Log log)
{
    /// <summary>Share of pixels. Emphasis changes several percent of a text; a blinking cursor stays far below.</summary>
    private const double ClearChange = 0.005;

    private static readonly TimeSpan StepLimit = TimeSpan.FromSeconds(15);

    /// <summary>The first time takes longer: browsers prepare their pages only when a program asks for the text.</summary>
    private static readonly TimeSpan FirstLimit = TimeSpan.FromSeconds(25);

    private readonly nint _window = target.Window;

    /// <summary>Runs all steps and leaves the overlay switched off.</summary>
    /// <param name="find">Gets the place of the text to compare. Asked only after the app has found the text.</param>
    /// <param name="checkDetails">More checks with the pictures without and with overlay.</param>
    public void Run(Func<NativeRect> find, Action<Picture, Picture, NativeRect>? checkDetails = null)
    {
        SetBounds(_window, 30, 30, 900, 640);
        BringToFront();
        var without = TakePicture("1-without");

        var clock = Stopwatch.StartNew();
        SwitchOn(FirstLimit);
        log.Write($"{name}: first switched on after {clock.ElapsedMilliseconds} ms.");
        target.LogTextFacts();
        CheckOverlay();
        if (GetForegroundWindow() != _window)
        {
            throw new StartTestException("The overlay took the focus from the window.");
        }

        var text = find();
        var with = TakePicture("2-with", picture => IsBolder(Part(picture, text), Part(without, text)));
        CompareInk(Part(with, text), Part(without, text));
        CheckClicksGoThrough(text);
        checkDetails?.Invoke(without, with, GetBounds(_window));

        CheckMove(with);
        CheckCover(with);
        CheckMinimize(with);
        CheckResize();
        CheckScroll();
        log.Write($"PASSED: {name}");
    }

    /// <summary>The overlay has to disappear with the window, and the app has to go on.</summary>
    public void CheckClose()
    {
        BringToFront();
        SwitchOn(StepLimit);
        NativeMethods.Close(_window);
        app.WaitForPageStatus("The window was closed.", StepLimit);
        app.WaitUntil("the overlay has gone with the window", StepLimit, () => app.FindPageOverlay() == 0);
    }

    public Picture Part(Picture whole, NativeRect area)
    {
        var window = GetBounds(_window);
        return whole.Crop(area.Left - window.Left, area.Top - window.Top, area.Right - area.Left, area.Bottom - area.Top);
    }

    public void RecordFailure()
    {
        try
        {
            if (IsWindow(_window))
            {
                AppDriver.Save(Capture(GetBounds(_window)), Path.Combine(outputFolder, $"{name}-failure.png"));
            }

            log.Write($"{name}: the app says \"{app.PageStatus}\" ({app.PageDetails}).");
        }
#pragma warning disable CA1031 // The original failure must be reported in any case.
        catch (Exception e)
#pragma warning restore CA1031
        {
            log.Write("The failure could not be recorded: " + e.Message);
        }
    }

    private static bool IsBolder(Picture with, Picture without) =>
        with.DifferenceTo(without) >= ClearChange && with.Ink() > without.Ink();

    [GeneratedRegex(@"(\d+) of (\d+) words")]
    private static partial Regex WordCount();

    private void CompareInk(Picture with, Picture without) => log.Write(FormattableString.Invariant(
        $"{name}: with and without overlay differ in {with.DifferenceTo(without):P2} of the pixels; ink {with.Ink():P2} and {without.Ink():P2}."));

    private void SwitchOn(TimeSpan limit)
    {
        // Ctrl+Shift+F9
        PressKeys(0x11, 0x10, 0x78);

        // The app must stay usable while the other program prepares and delivers its text.
        var slowest = 0L;
        app.WaitUntil("the overlay is on", limit, () =>
        {
            for (var i = 0; i < 10; i++)
            {
                var clock = Stopwatch.StartNew();
                if (!Answers(app.Window, 2000))
                {
                    throw new StartTestException("The app did not answer for 2 s.");
                }

                slowest = Math.Max(slowest, clock.ElapsedMilliseconds);
                Thread.Sleep(5);
            }

            return app.PageStatus.StartsWith("Emphasis is on.", StringComparison.Ordinal);
        });
        log.Write($"{name}: {app.PageStatus} Read and placed in {app.PageDetails}. The app answered within {slowest} ms.");

        var count = WordCount().Match(app.PageStatus);
        var (shown, total) = (Number(count.Groups[1].Value), Number(count.Groups[2].Value));
        if (shown < 20 || shown < total * 0.6)
        {
            throw new StartTestException($"Only {shown} of {total} words are emphasised.");
        }

        static int Number(string text) => int.TryParse(text, CultureInfo.InvariantCulture, out var value) ? value : 0;
    }

    private void SwitchOff()
    {
        PressKeys(0x11, 0x10, 0x78);
        app.WaitForPageStatus("Off.", StepLimit);
        app.WaitUntil("the overlay has gone", StepLimit, () => app.FindPageOverlay() == 0);
    }

    private void BringToFront()
    {
        Raise(_window);
        if (GetForegroundWindow() != _window && !SetForegroundWindow(_window))
        {
            // Windows does not let every program do this, but it cannot refuse a click on the title bar.
            var bounds = GetBounds(_window);
            Click((bounds.Left + bounds.Right) / 2, bounds.Top + 14);
        }

        app.WaitUntil($"{name} is active", TimeSpan.FromSeconds(5), () => GetForegroundWindow() == _window);
    }

    /// <summary>
    /// Takes a picture of the window as soon as two in a row are equal and the condition holds. The last picture is
    /// stored even if that never happens.
    /// </summary>
    private Picture TakePicture(string step, Func<Picture, bool>? condition = null)
    {
        // Out of the way, or things light up below it.
        SetPointer();
        Picture? last = null;
        try
        {
            app.WaitUntil($"picture \"{name}-{step}\" is steady and as expected", StepLimit, () =>
            {
                var picture = Capture(GetBounds(_window));
                var steady = last?.Width == picture.Width && last.Height == picture.Height
                    && picture.DifferenceTo(last) < 0.0005;
                last = picture;
                return steady && condition?.Invoke(picture) != false;
            });
        }
        finally
        {
            if (last is not null)
            {
                AppDriver.Save(last, Path.Combine(outputFolder, $"{name}-{step}.png"));
            }
        }

        return last!;
    }

    private static void SetPointer()
    {
        var screen = ScreenSize;
        MovePointer(screen.Width - 2, screen.Height / 2);
    }

    /// <summary>The overlay has to lie inside the window and directly above it.</summary>
    private void CheckOverlay() => app.WaitUntil("the overlay lies directly above the window and inside it", StepLimit, () =>
    {
        var overlay = app.FindPageOverlay();
        if (overlay == 0 || GetVisibleWindowsAbove(_window).FirstOrDefault() != overlay)
        {
            return false;
        }

        var (inner, outer) = (GetBounds(overlay), GetBounds(_window));
        return inner.Left >= outer.Left && inner.Top >= outer.Top && inner.Right <= outer.Right && inner.Bottom <= outer.Bottom
            && inner.Right - inner.Left > 300 && inner.Bottom - inner.Top > 300;
    });

    private void CheckClicksGoThrough(NativeRect text)
    {
        if (GetWindowAt((text.Left + text.Right) / 2, (text.Top + text.Bottom) / 2) != _window)
        {
            throw new StartTestException("A click on the text would not reach the window.");
        }

        log.Write($"OK: {name}: clicks go through the overlay, and the window kept the focus.");
    }

    private void CheckMove(Picture with)
    {
        var overlay = app.FindPageOverlay();
        var (window, before) = (GetBounds(_window), GetBounds(overlay));
        SetBounds(_window, window.Left + 60, window.Top + 40, window.Right - window.Left, window.Bottom - window.Top);
        var clock = Stopwatch.StartNew();
        app.WaitUntil("the overlay follows the window", StepLimit, () =>
        {
            var after = GetBounds(overlay);
            return Math.Abs(after.Left - before.Left - 60) <= 1 && Math.Abs(after.Top - before.Top - 40) <= 1;
        });
        log.Write($"{name}: the overlay followed after at most {clock.ElapsedMilliseconds} ms.");
        TakePicture("3-moved", picture => picture.DifferenceTo(with) < ClearChange);
        CheckOverlay();
    }

    private void CheckCover(Picture with)
    {
        var bounds = GetBounds(_window);
        SetBounds(app.Window, bounds.Left + 250, bounds.Top + 200, 560, 420);
        Raise(app.Window);
        app.WaitUntil("the overlay stays below a window that covers the text", StepLimit, () =>
        {
            var above = GetVisibleWindowsAbove(_window);
            return above.IndexOf(app.FindPageOverlay()) == 0 && above.Contains(app.Window);
        });
        TakePicture("4-covered");
        BringToFront();
        TakePicture("5-in-front-again", picture => picture.DifferenceTo(with) < ClearChange);
        CheckOverlay();
    }

    private void CheckMinimize(Picture with)
    {
        Minimize(_window);
        app.WaitUntil("the overlay hides with the window", StepLimit, () => app.FindPageOverlay() == 0);
        Restore(_window);
        BringToFront();
        TakePicture("6-restored", picture => picture.DifferenceTo(with) < ClearChange);
        CheckOverlay();
    }

    private void CheckResize()
    {
        var bounds = GetBounds(_window);
        SetBounds(_window, bounds.Left, bounds.Top, bounds.Right - bounds.Left - 140, bounds.Bottom - bounds.Top - 60);
        CheckOverlay();
        TakePicture("7-resized");
    }

    /// <summary>After scrolling, emphasised and original text have to lie on each other again.</summary>
    private void CheckScroll()
    {
        var bounds = GetBounds(_window);
        var before = TakePicture("8-before-scrolling");
        ScrollDown((bounds.Left + bounds.Right) / 2, bounds.Bottom - 150, 5);
        var with = TakePicture("9-scrolled-with", picture => picture.DifferenceTo(before) >= ClearChange);

        // Time for the text to return; a picture right after scrolling could show the original.
        Thread.Sleep(1500);
        with = TakePicture("9-scrolled-with");
        CheckOverlay();
        SwitchOff();
        var without = TakePicture("10-scrolled-without");

        // The lower half: the page has text there in every position.
        var height = bounds.Bottom - bounds.Top;
        var area = new NativeRect(bounds.Left + 40, bounds.Top + (height / 2), bounds.Right - 60, bounds.Bottom - 50);
        CompareInk(Part(with, area), Part(without, area));
        if (!IsBolder(Part(with, area), Part(without, area)))
        {
            throw new StartTestException("After scrolling, the text with overlay is not bolder than without.");
        }
    }

    public static NativeRect ToRect(AutomationElement? element, string what)
    {
        var bounds = element?.Current.BoundingRectangle ?? throw new StartTestException($"There is no {what}.");
        return bounds.IsEmpty
            ? throw new StartTestException($"The {what} is not visible.")
            : new NativeRect((int)bounds.Left, (int)bounds.Top, (int)bounds.Right, (int)bounds.Bottom);
    }
}
