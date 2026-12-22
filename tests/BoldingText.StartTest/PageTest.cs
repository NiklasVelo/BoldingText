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

    private NativeRect _text;
    private bool _recorded;
    private bool _isBroken;

    /// <summary>Whether a step failed. The steps after it still ran, as far as possible.</summary>
    public bool HasFailed { get; private set; }

    /// <summary>Runs all steps and leaves the overlay switched off.</summary>
    /// <param name="find">Gets the place of the text to compare. Asked only after the app has found the text.</param>
    /// <param name="content">Colours by which the finished content can be told from an empty window.</param>
    /// <param name="changeContent">Changes much of the visible text, as typing or loading would.</param>
    /// <param name="checkDetails">More checks with the pictures without and with overlay.</param>
    public void Run(
        Func<NativeRect> find, IReadOnlyList<ExpectedColor> content, Action changeContent, Action<Picture, Picture>? checkDetails = null)
    {
        SetBounds(_window, 30, 30, 900, 640);
        BringToFront();

        // Everything later is compared with this picture. It must show the content, not a window that is still empty.
        var without = TakePicture(
            "1-without",
            picture => picture.FindMissing(content) is null,
            picture => $"the content is not drawn; missing: {picture.FindMissing(content) ?? "nothing"}",
            FirstLimit);

        // Without an overlay, there is nothing else to test.
        var clock = Stopwatch.StartNew();
        SwitchOn(FirstLimit);
        log.Write($"Measured: first switched on after {clock.ElapsedMilliseconds} ms.");
        LogDetails();
        target.LogTextFacts();
        if (GetForegroundWindow() != _window)
        {
            HasFailed = true;
            log.Write($"FAILED: The overlay took the focus from the window. Actual: {AppDriver.DescribeFront()}.");
        }

        Step("number of words", CheckWords);
        Step("place of the overlay", CheckOverlay);

        var text = find();
        _text = new NativeRect(
            text.Left - without.Left, text.Top - without.Top, text.Right - without.Left, text.Bottom - without.Top);
        Picture? with = null;
        Step("bolder text", () => with = TakePicture(
            "2-with",
            picture => IsBolder(Part(picture, text), Part(without, text)),
            picture => "expected bolder text; " + DescribeInk(Part(picture, text), Part(without, text))));

        // Even if it is not as expected, later steps can still show whether it stays the same.
        with ??= TakePicture("2-with-as-it-is");
        CompareInk(Part(with, text), Part(without, text));
        Step("original returns", () => CheckOriginal(without));
        Step("clicks", () => CheckClicksGoThrough(text));
        Step("details", () => checkDetails?.Invoke(without, with));

        Step("moving", () => CheckMove(with));
        Step("covering", () => CheckCover(with));
        Step("partly covered lines", () => CheckPartlyCovered(with));
        Step("selected area", () => CheckRegion(without, with));
        Step("minimising", () => CheckMinimize(with));
        Step("rest", MeasureRest);
        Step("another setting", () => CheckSetting(with, text));
        Step("another window", () => CheckOtherWindow(with));
        Step("resizing", CheckResize);
        Step("other content", () => CheckContent(changeContent));
        Step("scrolling", CheckScroll);
        if (app.FindPageOverlay() != 0)
        {
            SwitchOff();
        }

        target.MeasureVisibleRanges();
    }

    /// <summary>The overlay has to disappear with the window, and the app has to go on.</summary>
    public void CheckClose()
    {
        BringToFront();
        SwitchOn(StepLimit);
        CheckWords();
        NativeMethods.Close(_window);
        app.WaitForPageStatus("The window was closed.", StepLimit);
        app.WaitUntil("the overlay has gone with the window", StepLimit, () => app.FindPageOverlay() == 0, DescribeOrder);
    }

    public static Picture Part(Picture whole, NativeRect area) =>
        whole.CropScreen(area.Left, area.Top, area.Right, area.Bottom);

    /// <summary>Stores what helps to find the cause. Each piece on its own: the app or the program may be gone.</summary>
    public void RecordFailure()
    {
        RecordState("failure");
        if (IsWindow(_window))
        {
            // Last, because it can take long.
            Record("the time for the visible ranges", target.MeasureVisibleRanges);
        }
    }

    /// <summary>
    /// Runs a step. If it fails, the others still run: the window is brought back to front and the overlay switched on
    /// again if necessary. The part has failed in any case.
    /// </summary>
    private void Step(string what, Action check)
    {
        if (_isBroken)
        {
            log.Write($"FAILED: Not run: {what}, because the test could not go on.");
            log.Write($"Measured: step \"{what}\": not run.");
            return;
        }

        try
        {
            check();
            log.Write($"OK: step \"{what}\".");
            log.Write($"Measured: step \"{what}\": passed.");
        }
#pragma warning disable CA1031 // The other steps should still run.
        catch (Exception e)
#pragma warning restore CA1031
        {
            HasFailed = true;
            log.Write($"FAILED: Step \"{what}\": {StartTestException.Describe(e)}");
            log.Write($"Measured: step \"{what}\": FAILED.");
            RecordState(what.Replace(' ', '-'));
            try
            {
                Recover();
            }
#pragma warning disable CA1031
            catch (Exception second)
#pragma warning restore CA1031
            {
                _isBroken = true;
                log.Write($"FAILED: The test could not go on after that: {StartTestException.Describe(second)}");
            }
        }
    }

    private void Recover()
    {
        if (IsIconic(_window))
        {
            Restore(_window);
        }

        app.LiftRegion();
        BringToFront();
        if (app.FindPageOverlay() == 0)
        {
            SwitchOn(StepLimit);
        }
        else
        {
            app.WaitForPageStatus("Emphasis is on.", StepLimit);
        }
    }

    private void RecordState(string what)
    {
        if (IsWindow(_window))
        {
            Record("the picture", () =>
                AppDriver.Save(Capture(GetBounds(_window)), Path.Combine(outputFolder, $"{name}-failure-{what}.png")));
        }

        // Once is enough: the first failure says most, and the space for annotations is limited.
        if (_recorded)
        {
            return;
        }

        _recorded = true;
        Record("the window in front", () => log.Write($"Measured: at the first failure, {AppDriver.DescribeFront()}."));
        Record("the report of the app", LogDetails);
        if (IsWindow(_window))
        {
            Record("the facts about the text", target.LogTextFacts);
        }
    }

    /// <summary>What the app tells about its last capture, one fact per line.</summary>
    private void LogDetails() => log.Write($"Measured: {app.PageStatus}\n{app.PageDetails}");

    private void Record(string what, Action record)
    {
        try
        {
            record();
        }
#pragma warning disable CA1031 // The original failure must be reported in any case.
        catch (Exception e)
#pragma warning restore CA1031
        {
            log.Write($"Could not record {what}: {e.GetType().Name}: {e.Message}");
        }
    }

    private static bool IsBolder(Picture with, Picture without) =>
        with.DifferenceTo(without) >= ClearChange && with.Ink() > without.Ink();

    [GeneratedRegex(@"(\d+) of (\d+) words")]
    private static partial Regex WordCount();

    private void CompareInk(Picture with, Picture without) => log.Write($"Measured: {DescribeInk(with, without)}.");

    public static string DescribeInk(Picture with, Picture without) => FormattableString.Invariant(
        $"with and without overlay differ in {with.DifferenceTo(without):P2} of the pixels (clear is {ClearChange:P2}), ink {with.Ink():P2} and {without.Ink():P2}");

    private string DescribeSame(Picture picture, Picture expected) => FormattableString.Invariant(
        $"expected the same picture as before, but {picture.DifferenceTo(expected):P2} of the pixels differ (limit {ClearChange:P2}): ")
        + picture.DescribeDifference(expected, _text.Left, _text.Top, _text.Right, _text.Bottom)
        + $"\nEarlier picture: {expected.Circumstances}\nThis picture: {DescribeCircumstances()}";

    /// <summary>The windows that matter for the place of the overlay.</summary>
    private string DescribeOrder()
    {
        var overlay = app.FindPageOverlay();
        var above = GetVisibleWindowsAbove(_window);
        return $"the target is {(IsWindow(_window) ? AppDriver.Describe(_window) : "closed")}, the overlay is {AppDriver.Describe(overlay)}, "
            + $"position {above.IndexOf(overlay)} of {above.Count} above the target (0 is directly above; -1 is not above), "
            + $"directly above is {AppDriver.Describe(above.FirstOrDefault())}";
    }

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
        },
        app.DescribePageStatus);
        log.Write($"Measured: {app.PageStatus} The app answered within {slowest} ms.");
    }

    private void CheckWords()
    {
        var (shown, total) = CountWords();
        if (shown < 20 || shown < total * 0.6)
        {
            throw new StartTestException(
                $"Expected at least 20 words and 60 % of them emphasised. Actual: {shown} of {total}.");
        }
    }

    private (int Shown, int Total) CountWords()
    {
        var count = WordCount().Match(app.PageStatus);
        return (Number(count.Groups[1].Value), Number(count.Groups[2].Value));

        static int Number(string text) => int.TryParse(text, CultureInfo.InvariantCulture, out var value) ? value : 0;
    }

    private void SwitchOff()
    {
        PressKeys(0x11, 0x10, 0x78);
        app.WaitForPageStatus("Off.", StepLimit);
        app.WaitUntil("the overlay has gone", StepLimit, () => app.FindPageOverlay() == 0, DescribeOrder);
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

        app.WaitUntil($"{name} is active", TimeSpan.FromSeconds(5), () => GetForegroundWindow() == _window, AppDriver.DescribeFront);
    }

    /// <summary>
    /// Takes a picture of the window as soon as two in a row are equal and the condition holds. The last picture is
    /// stored even if that never happens.
    /// </summary>
    private Picture TakePicture(
        string step,
        Func<Picture, bool>? condition = null,
        Func<Picture, string>? describe = null,
        TimeSpan? limit = null)
    {
        var difference = 1.0;
        // Out of the way, or things light up below it.
        SetPointer();
        Picture? last = null;
        try
        {
            app.WaitUntil($"picture \"{name}-{step}\" is steady and as expected", limit ?? StepLimit, () =>
            {
                var picture = Capture(GetVisibleBounds(_window));
                difference = last?.Width == picture.Width && last.Height == picture.Height ? picture.DifferenceTo(last) : 1;
                last = picture;
                return difference < 0.0005 && condition?.Invoke(picture) != false;
            },
            () => FormattableString.Invariant(
                $"the last two pictures differ in {difference:P2} (steady is below 0.05 %)")
                + (last is not null && describe is not null ? "; " + describe(last) : string.Empty)
                + $"; {app.DescribePageStatus()}");
        }
        finally
        {
            if (last is not null)
            {
                AppDriver.Save(last, Path.Combine(outputFolder, $"{name}-{step}.png"));
            }
        }

        return last! with { Circumstances = DescribeCircumstances() };
    }

    /// <summary>What a picture taken now depends on, in one line.</summary>
    private string DescribeCircumstances() => FormattableString.Invariant(
        $"at {log.Elapsed.TotalSeconds:0.00} s, {AppDriver.DescribeFront()}, target at {GetBounds(_window)}, {target.DescribeScrolling()}");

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
    },
    DescribeOrder);

    private void CheckClicksGoThrough(NativeRect text)
    {
        var reached = GetWindowAt((text.Left + text.Right) / 2, (text.Top + text.Bottom) / 2);
        if (reached != _window)
        {
            throw new StartTestException(
                $"A click on the text would not reach the window. Actual: it reaches {AppDriver.Describe(reached)}.");
        }

        log.Write($"OK: {name}: clicks go through the overlay, and the window kept the focus.");
    }

    /// <summary>
    /// Switched off, the window has to look as before. This also proves that the first picture is valid for comparison:
    /// the content has neither changed nor moved since.
    /// </summary>
    private void CheckOriginal(Picture without)
    {
        SwitchOff();
        TakePicture(
            "2-without-again",
            picture => picture.DifferenceTo(without) < ClearChange,
            picture => DescribeSame(picture, without));
        SwitchOn(StepLimit);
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
        },
        () => $"it was at {before} and is at {GetBounds(overlay)}; expected 60 further right and 40 further down");
        log.Write($"Measured: the overlay followed after at most {clock.ElapsedMilliseconds} ms.");
        TakePicture("3-moved", picture => picture.DifferenceTo(with) < ClearChange, picture => DescribeSame(picture, with));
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
        },
        DescribeOrder);
        TakePicture("4-covered");
        BringToFront();
        TakePicture("5-in-front-again", picture => picture.DifferenceTo(with) < ClearChange, picture => DescribeSame(picture, with));
        CheckOverlay();
    }

    /// <summary>
    /// Another window covers half of the lines, first on the right and then on the left. The other half has to be
    /// emphasised, and the pixels of the covering window must not change.
    /// </summary>
    private void CheckPartlyCovered(Picture with)
    {
        const int width = 560;
        const int height = 420;
        foreach (var side in new[] { "right", "left" })
        {
            var here = GetVisibleBounds(_window);
            var text = new NativeRect(
                here.Left + _text.Left, here.Top + _text.Top, here.Left + _text.Right, here.Top + _text.Bottom);
            var middle = (text.Left + text.Right) / 2;
            SwitchOff();
            SetBounds(app.Window, side == "right" ? middle : middle - width, text.Top - 20, width, height);
            Raise(app.Window);
            var without = TakePicture($"covered-{side}-without");
            SwitchOn(StepLimit);

            var cover = GetBounds(app.Window);
            var bottom = Math.Min(text.Bottom, cover.Bottom);
            var visible = side == "right"
                ? text with { Right = cover.Left - 4, Bottom = bottom }
                : text with { Left = cover.Right + 4, Bottom = bottom };
            var covered = TakePicture(
                $"covered-{side}-with",
                picture => IsBolder(Part(picture, visible), Part(without, visible)),
                picture => "expected bolder text beside the covering window; "
                    + DescribeInk(Part(picture, visible), Part(without, visible))
                    + $"; not emphasised: {app.GetDetail("not emphasised")}");
            var (shown, total) = CountWords();
            log.Write($"Measured: half covered on the {side}: {shown} of {total} words; not emphasised: "
                + $"{app.GetDetail("not emphasised")}; beside the window, {DescribeInk(Part(covered, visible), Part(without, visible))}.");

            // What the covering window draws itself, as far as it lies in the picture.
            var own = GetVisibleBounds(app.Window);
            var above = new NativeRect(
                Math.Max(own.Left, here.Left), Math.Max(own.Top, here.Top), Math.Min(own.Right, here.Right), Math.Min(own.Bottom, here.Bottom));
            var changed = Part(covered, above).DifferenceTo(Part(without, above));
            if (changed > 0)
            {
                throw new StartTestException(FormattableString.Invariant(
                    $"Expected: nothing is drawn on the window that covers the text on the {side}. Actual: {changed:P3} of its pixels differ."));
            }

            BringToFront();
        }

        TakePicture("uncovered", picture => picture.DifferenceTo(with) < ClearChange, picture => DescribeSame(picture, with));
        CheckOverlay();
    }

    /// <summary>
    /// Draws an area over the upper left quarter of the text: only there, words may be emphasised. Lifted again,
    /// everything has to be as before.
    /// </summary>
    private void CheckRegion(Picture without, Picture with)
    {
        var here = GetVisibleBounds(_window);
        var inside = _text with { Right = (_text.Left + _text.Right) / 2, Bottom = (_text.Top + _text.Bottom) / 2 };
        app.SelectRegion(new NativeRect(
            here.Left + inside.Left - 4, here.Top + inside.Top - 4, here.Left + inside.Right, here.Top + inside.Bottom));
        app.WaitUntil(
            "only the selected area is emphasised",
            StepLimit,
            () => app.PageStatus.StartsWith("Emphasis is on.", StringComparison.Ordinal)
                && app.PageStatus.Contains("Only in the selected area", StringComparison.Ordinal),
            app.DescribePageStatus);
        app.WaitUntil("the window is active again", StepLimit, () => GetForegroundWindow() == _window, AppDriver.DescribeFront);

        // All pictures have the same size, so the same place in each is the same text.
        var right = _text with { Left = inside.Right + 1, Bottom = inside.Bottom };
        var below = _text with { Top = inside.Bottom + 1 };
        var picture = TakePicture(
            "area",
            picture => IsBolder(Cut(picture, inside), Cut(without, inside)),
            picture => "expected bolder text in the area; " + DescribeInk(Cut(picture, inside), Cut(without, inside)));
        var (shown, total) = CountWords();
        var outside = Math.Max(
            Cut(picture, right).DifferenceTo(Cut(without, right)), Cut(picture, below).DifferenceTo(Cut(without, below)));
        log.Write(FormattableString.Invariant(
            $"Measured: in the selected area, {shown} of {total} words; {DescribeInk(Cut(picture, inside), Cut(without, inside))}; outside of it, {outside:P3} of the pixels differ."));
        if (outside >= 0.0005)
        {
            throw new StartTestException(FormattableString.Invariant(
                $"Expected: outside of the selected area the text stays as it is. Actual: {outside:P3} of the pixels differ."));
        }

        AppDriver.PressRegionShortcut();
        TakePicture("area-lifted", now => now.DifferenceTo(with) < ClearChange, now => DescribeSame(now, with));
        CheckOverlay();

        static Picture Cut(Picture whole, NativeRect area) =>
            whole.Crop(area.Left, area.Top, area.Right - area.Left, area.Bottom - area.Top);
    }

    private void CheckMinimize(Picture with)
    {
        Minimize(_window);
        app.WaitUntil("the overlay hides with the window", StepLimit, () => app.FindPageOverlay() == 0, DescribeOrder);
        Restore(_window);
        BringToFront();
        TakePicture("6-restored", picture => picture.DifferenceTo(with) < ClearChange, picture => DescribeSame(picture, with));
        CheckOverlay();
    }

    /// <summary>Nothing happens and nobody touches the computer: then the app should have next to nothing to do.</summary>
    private void MeasureRest()
    {
        SetPointer();
        Thread.Sleep(3000);
        var (clock, app0, target0) = (Stopwatch.StartNew(), app.ProcessorTime, target.ProcessorTime);
        Thread.Sleep(8000);
        var time = clock.Elapsed;
        log.Write(FormattableString.Invariant(
            $"Measured: at rest for {time.TotalSeconds:0} s, the app uses {(app.ProcessorTime - app0) / time:P1} of one processor, {name} {(target.ProcessorTime - target0) / time:P1}."));
    }

    /// <summary>
    /// Every setting has to change the text at once, more length and weight must not lead to fewer emphasised words, and
    /// the way back has to lead to the same picture.
    /// </summary>
    private void CheckSetting(Picture with, NativeRect text)
    {
        // The window has moved since the place of the text was asked.
        var here = GetVisibleBounds(_window);
        var place = new NativeRect(
            text.Left - with.Left + here.Left,
            text.Top - with.Top + here.Top,
            text.Right - with.Left + here.Left,
            text.Bottom - with.Top + here.Top);
        var (words, _) = CountWords();
        var before = Part(with, text);
        try
        {
            foreach (var percent in new[] { 60, 80, 100 })
            {
                Change($"length {percent} %, weight Bold", () => app.SetPercent(percent), words);
                before = Part(
                    TakePicture(
                        $"setting-{percent}",
                        picture => IsBolder(Part(picture, place), before),
                        picture => "expected bolder text than with the length before; " + DescribeInk(Part(picture, place), before)),
                    place);
            }

            // Not every font has a heavier face, so this need not look different. It must not cost words, though.
            Change("length 100 %, weight Black", () => app.ChooseWeight("Black"), words);
            TakePicture("setting-100-black");
        }
        finally
        {
            app.ChooseWeight("Bold");
            app.SetPercent(40);
            BringToFront();
        }

        TakePicture("setting-40", picture => picture.DifferenceTo(with) < ClearChange, picture => DescribeSame(picture, with));
        LogSetting("length 40 %, weight Bold");
    }

    /// <summary>
    /// Changes a setting and waits until the app has read the uncovered window again. Using the settings window can bring
    /// it to the front, where it covers the text; the app then rightly leaves out the lines below it.
    /// </summary>
    private void Change(string setting, Action change, int minimumWords)
    {
        var before = CountCaptures();
        change();
        if (GetVisibleWindowsAbove(_window).Contains(app.SettingsHandle))
        {
            log.Write($"Measured: {setting}: the settings window came above the target; the target is brought to the front again.");
        }

        BringToFront();
        app.WaitUntil(
            $"the app has applied {setting}",
            StepLimit,
            () => CountCaptures() > before
                && app.PageStatus.StartsWith("Emphasis is on.", StringComparison.Ordinal)
                && app.GetDetail("covering windows") == "none",
            () => $"{app.DescribePageStatus()}, captures {before} before and {CountCaptures()} now, covering windows {app.GetDetail("covering windows")}, covering window {app.GetDetail("covering window")}");
        LogSetting(setting);
        var (shown, _) = CountWords();
        if (shown < minimumWords)
        {
            throw new StartTestException(
                $"Expected with {setting}: at least as many words as with 40 %, {minimumWords}. Actual: {shown}; not emphasised: {app.GetDetail("not emphasised")}.");
        }
    }

    private int CountCaptures() =>
        int.TryParse(app.GetDetail("captures"), CultureInfo.InvariantCulture, out var count) ? count : 0;

    private void LogSetting(string setting)
    {
        var (shown, total) = CountWords();
        log.Write($"Measured: {setting}: {shown} of {total} words; not emphasised: {app.GetDetail("not emphasised")}.");
    }

    /// <summary>The emphasis has to move on to the window in front, and back.</summary>
    private void CheckOtherWindow(Picture with)
    {
        using (var other = new OwnWindow("Window for the start test", () => new System.Windows.Controls.TextBox
        {
            Text = TestPage.ShortText,
            FontSize = 18,
            IsReadOnly = true,
            AcceptsReturn = true,
        }))
        {
            Raise(other.Handle);
            var bounds = GetBounds(other.Handle);
            Click(bounds.Left + 200, bounds.Bottom - 20);
            app.WaitUntil("the other window is active", TimeSpan.FromSeconds(5), () => GetForegroundWindow() == other.Handle, AppDriver.DescribeFront);
            app.WaitUntil(
                "the emphasis has moved to the other window",
                StepLimit,
                () => app.PageStatus.StartsWith("Emphasis is on.", StringComparison.Ordinal)
                    && app.FindPageOverlay() is var overlay and not 0
                    && GetVisibleWindowsAbove(other.Handle).FirstOrDefault() == overlay
                    && GetBounds(overlay).Left >= bounds.Left && GetBounds(overlay).Right <= bounds.Right,
                () => $"{app.DescribePageStatus()}; the overlay is {AppDriver.Describe(app.FindPageOverlay())}, the window {bounds}");
            AppDriver.Save(Capture(bounds), Path.Combine(outputFolder, $"{name}-other-window.png"));
            BringToFront();
        }

        TakePicture("back-in-front", picture => picture.DifferenceTo(with) < ClearChange, picture => DescribeSame(picture, with));
        CheckOverlay();
    }

    /// <summary>
    /// Changes the text and films what can be seen. Every picture has to show the new text, either in its original look
    /// or correctly emphasised. Anything else is old text above new, which may last only for a moment.
    /// </summary>
    private void CheckContent(Action change)
    {
        var limit = TimeSpan.FromMilliseconds(1500);
        TakePicture("before-change");
        var frames = new List<(TimeSpan Time, Picture Picture)>();
        change();
        SetPointer();
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(4))
        {
            var time = clock.Elapsed;
            frames.Add((time, Capture(GetVisibleBounds(_window))));
            Thread.Sleep(50);
        }

        var with = TakePicture("changed-with");
        CheckOverlay();
        SwitchOff();
        var without = TakePicture("changed-without");
        if (with.DifferenceTo(without) < ClearChange)
        {
            throw new StartTestException($"The new text is not emphasised. Actual: {DescribeInk(with, without)}.");
        }

        // Switched on again, everything is read afresh. The overlay that had followed the change must look the same.
        SwitchOn(StepLimit);
        TakePicture("changed-with-again", picture => picture.DifferenceTo(with) < ClearChange, picture => DescribeSame(picture, with));

        var old = frames.FindLastIndex(frame =>
            frame.Picture.DifferenceTo(with) >= ClearChange && frame.Picture.DifferenceTo(without) >= ClearChange);
        var last = old < 0 ? TimeSpan.Zero : frames[old].Time;
        log.Write(FormattableString.Invariant(
            $"Measured: after the change, old text was seen for at most {last.TotalMilliseconds:0} ms ({frames.Count} pictures in {frames[^1].Time.TotalMilliseconds:0} ms)."));
        if (last > limit)
        {
            AppDriver.Save(frames[old].Picture, Path.Combine(outputFolder, $"{name}-old-text.png"));
            throw new StartTestException(FormattableString.Invariant(
                $"Expected: old text disappears within {limit.TotalMilliseconds:0} ms. Actual: still seen after {last.TotalMilliseconds:0} ms."));
        }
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
        var with = TakePicture("9-scrolled-with", picture => picture.DifferenceTo(before) >= ClearChange,
            _ => "expected another picture than before scrolling");

        // Time for the text to return; a picture right after scrolling could show the original.
        Thread.Sleep(1500);
        with = TakePicture("9-scrolled-with");
        CheckOverlay();
        SwitchOff();
        var without = TakePicture("10-scrolled-without");

        // The lower half: the page has text there in every position.
        var area = new NativeRect(
            with.Left + 40, with.Top + (with.Height / 2), with.Left + with.Width - 60, with.Top + with.Height - 50);
        CompareInk(Part(with, area), Part(without, area));
        if (!IsBolder(Part(with, area), Part(without, area)))
        {
            throw new StartTestException(
                $"After scrolling, the text with overlay is not bolder than without. Actual: {DescribeInk(Part(with, area), Part(without, area))}.");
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
