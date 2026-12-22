using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using static BoldingText.StartTest.NativeMethods;

namespace BoldingText.StartTest;

/// <summary>
/// Uses the app on a window that shows text but does not share it, so that only text recognition helps. A password field
/// stands among the text.
/// </summary>
internal sealed partial class RecognitionTest(AppDriver app, string outputFolder, Log log)
{
    /// <summary>Share of pixels, as for the other programs.</summary>
    private const double ClearChange = 0.005;

    private static readonly TimeSpan StepLimit = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan FirstLimit = TimeSpan.FromSeconds(25);

    private static readonly string FirstText = TestPage.GetParagraph(0, 4);
    private static readonly string SecondText = TestPage.GetParagraph(3, 3);

    private nint _window;

    public void Run()
    {
        var languages = AskForLanguages();
        log.Write($"Measured: languages of Windows for text recognition: {languages ?? "unknown"}.");

        TextBlock? first = null;
        using var window = new OwnWindow(
            "Window for the start test",
            () =>
            {
                first = CreateText("first", FirstText, "Segoe UI", 18);
                var second = CreateText("second", SecondText, "Georgia", 20);
                second.Background = new SolidColorBrush(Color.FromRgb(0x20, 0x28, 0x30));
                second.Foreground = Brushes.White;
                var secret = new PasswordBox { Password = TestPage.Secret, FontSize = 18, Margin = new Thickness(0, 0, 0, 16) };
                AutomationProperties.SetAutomationId(secret, "secret");
                return new StackPanel { Children = { first, secret, second } };
            },
            width: 800,
            height: 560);
        _window = window.Handle;
        BringToFront();
        SetPointer();
        var without = TakePicture("without");

        var clock = Stopwatch.StartNew();
        PressShortcut();
        app.WaitUntil(
            "the app has recognised the text or says why not",
            FirstLimit,
            () => IsOn || app.PageStatus.Contains("language pack", StringComparison.Ordinal),
            app.DescribePageStatus);
        log.Write($"Measured: text recognition, first switched on after {clock.ElapsedMilliseconds} ms.");
        log.Write($"Measured: {app.PageStatus}\n{app.PageDetails}");
        if (!IsOn)
        {
            if (languages is { Length: > 0 })
            {
                throw new StartTestException($"Windows can recognise text in {languages}, but the app does not find it.");
            }

            // That it is said is checked; the rest cannot be.
            app.WaitForPageStatus("No readable text found in this window.", StepLimit);
            throw new StartTestException(
                $"{LogReport.NotRun}: this computer has no language pack with text recognition"
                + (languages is null ? " (the app says so; asking Windows itself failed)" : string.Empty)
                + ", so nothing was recognised. The app says so in its message.");
        }

        CheckWords(FirstText, SecondText);
        var with = TakePicture(
            "with",
            picture => IsBolder(picture, without, "first") && IsLighter(picture, without, "second"),
            picture => $"first text: {Describe(picture, without, "first")}; second text: {Describe(picture, without, "second")}");
        log.Write($"Measured: recognised text: first, {Describe(with, without, "first")}; second, {Describe(with, without, "second")}.");
        ExpectSame(with, without, "secret", "the password field stays as it is");
        if (GetForegroundWindow() != _window)
        {
            throw new StartTestException($"The overlay took the focus from the window. Actual: {AppDriver.DescribeFront()}.");
        }

        CheckMove(with);
        CheckRegion(without, with);
        MeasureRest();
        CheckContent(() => window.Invoke(() => first!.Text = TestPage.GetParagraph(2, 4)));
    }

    private static TextBlock CreateText(string id, string text, string font, double size)
    {
        var block = new TextBlock
        {
            Text = text,
            FontFamily = new FontFamily(font),
            FontSize = size,
            Foreground = Brushes.Black,
            TextWrapping = TextWrapping.Wrap,
            Padding = new Thickness(8),
            Margin = new Thickness(0, 0, 0, 16),
        };
        AutomationProperties.SetAutomationId(block, id);
        return block;
    }

    /// <summary>
    /// Asks Windows without the app, so that a fault of the app is not taken for a missing language.
    /// </summary>
    /// <returns>The languages, empty if there are none, null if that could not be found out.</returns>
    private string? AskForLanguages()
    {
        const string command =
            "$null = [Windows.Media.Ocr.OcrEngine, Windows.Foundation, ContentType = WindowsRuntime]; "
            + "'languages:' + (([Windows.Media.Ocr.OcrEngine]::AvailableRecognizerLanguages | ForEach-Object { $_.LanguageTag }) -join ' ')";
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe"))
            {
                ArgumentList = { "-NoProfile", "-NonInteractive", "-Command", command },
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            })!;
            var reading = process.StandardOutput.ReadToEndAsync();
            if (!reading.Wait(TimeSpan.FromSeconds(30)))
            {
                process.Kill();
                return null;
            }

            var answer = reading.Result.Trim();
            const string start = "languages:";
            return answer.StartsWith(start, StringComparison.Ordinal) ? answer[start.Length..] : null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            log.Write("Windows could not be asked for its languages: " + e.Message);
            return null;
        }
    }

    [GeneratedRegex(@"(\d+) of (\d+) words")]
    private static partial Regex WordCount();

    private bool IsOn => app.PageStatus.StartsWith("Emphasis is on.", StringComparison.Ordinal);

    // Ctrl+Shift+F9
    private static void PressShortcut() => PressKeys(0x11, 0x10, 0x78);

    private static void SetPointer() => MovePointer(ScreenSize.Width - 2, ScreenSize.Height / 2);

    private void BringToFront()
    {
        Raise(_window);
        if (GetForegroundWindow() != _window && !SetForegroundWindow(_window))
        {
            var bounds = GetBounds(_window);
            Click((bounds.Left + bounds.Right) / 2, bounds.Top + 14);
        }

        app.WaitUntil(
            "the window without shared text is active",
            TimeSpan.FromSeconds(5),
            () => GetForegroundWindow() == _window,
            AppDriver.DescribeFront);
    }

    /// <summary>Unlike with other programs, the test knows what is there. So words that were not recognised count too.</summary>
    private void CheckWords(params string[] texts)
    {
        var known = texts.Sum(text => text.Split(' ').Length);
        var count = WordCount().Match(app.PageStatus);
        var shown = count.Success ? int.Parse(count.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
        var recognized = count.Success ? int.Parse(count.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
        log.Write(FormattableString.Invariant(
            $"Measured: text recognition: {known} words on screen, {recognized} recognised, {shown} emphasised ({(double)shown / known:P0}); not emphasised: {app.GetDetail("not emphasised")}."));
        if (shown < 20 || shown < known * 0.6)
        {
            throw new StartTestException($"Expected at least 20 words and 60 % of all emphasised. Actual: {shown} of {known}.");
        }
    }

    private void CheckMove(Picture with)
    {
        var bounds = GetBounds(_window);
        SetBounds(_window, bounds.Left + 40, bounds.Top + 30, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
        TakePicture("moved", picture => picture.DifferenceTo(with) < ClearChange, picture => DescribeSame(picture, with));
    }

    private void CheckRegion(Picture without, Picture with)
    {
        var text = Find("first");
        app.SelectRegion(text with { Left = text.Left - 4, Top = text.Top - 4, Bottom = text.Bottom + 4 });
        app.WaitUntil(
            "text is recognised only in the selected area",
            StepLimit,
            () => IsOn && app.PageStatus.Contains("Only in the selected area", StringComparison.Ordinal),
            app.DescribePageStatus);
        BringToFront();
        SetPointer();
        var picture = TakePicture(
            "area", now => IsBolder(now, without, "first"), now => $"first text: {Describe(now, without, "first")}");
        log.Write($"Measured: recognised in the selected area: {app.PageStatus} {Describe(picture, without, "first")}.");
        ExpectSame(picture, without, "second", "text outside of the selected area stays as it is");
        AppDriver.PressRegionShortcut();
        TakePicture("area-lifted", now => now.DifferenceTo(with) < ClearChange, now => DescribeSame(now, with));
    }

    /// <summary>Pictures are compared instead of asking the program; this shows what that costs.</summary>
    private void MeasureRest()
    {
        SetPointer();
        Thread.Sleep(3000);
        var (clock, before) = (Stopwatch.StartNew(), app.ProcessorTime);
        Thread.Sleep(5000);
        log.Write(FormattableString.Invariant(
            $"Measured: at rest after text recognition, the app uses {(app.ProcessorTime - before) / clock.Elapsed:P1} of one processor."));
    }

    /// <summary>The window does not tell that its text has changed. The app has to see it.</summary>
    private void CheckContent(Action change)
    {
        var limit = TimeSpan.FromMilliseconds(1500);
        var frames = new List<(TimeSpan Time, Picture Picture)>();
        change();
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(5))
        {
            var time = clock.Elapsed;
            frames.Add((time, Capture(GetVisibleBounds(_window))));
            Thread.Sleep(50);
        }

        app.WaitUntil("the new text is recognised", StepLimit, () => IsOn, app.DescribePageStatus);
        var with = TakePicture("changed-with");
        PressShortcut();
        app.WaitForPageStatus("Off.", StepLimit);
        app.WaitUntil("the overlay has gone", StepLimit, () => app.FindPageOverlay() == 0);
        var without = TakePicture("changed-without");
        if (!IsBolder(with, without, "first"))
        {
            throw new StartTestException($"The new text is not emphasised. Actual: {Describe(with, without, "first")}.");
        }

        ExpectSame(with, without, "secret", "the password field still stays as it is");
        var old = frames.FindLastIndex(frame =>
            frame.Picture.DifferenceTo(with) >= ClearChange && frame.Picture.DifferenceTo(without) >= ClearChange);
        var last = old < 0 ? TimeSpan.Zero : frames[old].Time;
        log.Write(FormattableString.Invariant(
            $"Measured: after a change that was not reported, old letters were seen for at most {last.TotalMilliseconds:0} ms ({frames.Count} pictures)."));
        if (last > limit)
        {
            AppDriver.Save(frames[old].Picture, Path.Combine(outputFolder, "recognition-old-text.png"));
            throw new StartTestException(FormattableString.Invariant(
                $"Expected: old letters disappear within {limit.TotalMilliseconds:0} ms. Actual: still seen after {last.TotalMilliseconds:0} ms."));
        }
    }

    private void ExpectSame(Picture with, Picture without, string id, string what)
    {
        var (now, before) = (Part(with, id), Part(without, id));
        if (now.DifferenceTo(before) > 0)
        {
            throw new StartTestException($"Expected: {what}, without a different pixel. Actual: {PageTest.DescribeInk(now, before)}.");
        }

        log.Write($"OK: {what}, without a different pixel.");
    }

    private bool IsBolder(Picture with, Picture without, string id) =>
        Part(with, id).DifferenceTo(Part(without, id)) >= ClearChange && Part(with, id).Ink() > Part(without, id).Ink();

    /// <summary>On a dark background, bolder text means more light.</summary>
    private bool IsLighter(Picture with, Picture without, string id) =>
        Part(with, id).DifferenceTo(Part(without, id)) >= ClearChange && Part(with, id).Ink() < Part(without, id).Ink();

    private string Describe(Picture with, Picture without, string id) => PageTest.DescribeInk(Part(with, id), Part(without, id));

    private static string DescribeSame(Picture picture, Picture expected) => FormattableString.Invariant(
        $"expected the same picture as before, but {picture.DifferenceTo(expected):P2} of the pixels differ (limit {ClearChange:P2})");

    private NativeRect Find(string id) => PageTest.ToRect(
        AutomationElement.FromHandle(_window).FindFirst(
            TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id)),
        $"element \"{id}\"");

    /// <summary>The same place in every picture, wherever the window was when it was taken.</summary>
    private Picture Part(Picture picture, string id)
    {
        var (element, window) = (Find(id), GetVisibleBounds(_window));
        return picture.Crop(
            element.Left - window.Left, element.Top - window.Top, element.Right - element.Left, element.Bottom - element.Top);
    }

    /// <summary>Takes a picture of the window as soon as two in a row are equal and the condition holds.</summary>
    private Picture TakePicture(string name, Func<Picture, bool>? condition = null, Func<Picture, string>? describe = null)
    {
        Picture? last = null;
        try
        {
            app.WaitUntil(
                $"picture \"recognition-{name}\" is steady and as expected",
                StepLimit,
                () =>
                {
                    var picture = Capture(GetVisibleBounds(_window));
                    var steady = last is not null && picture.DifferenceTo(last) < 0.0005;
                    last = picture;
                    return steady && condition?.Invoke(picture) != false;
                },
                () => (last is not null && describe is not null ? describe(last) + "; " : string.Empty) + app.DescribePageStatus());
        }
        finally
        {
            if (last is not null)
            {
                AppDriver.Save(last, Path.Combine(outputFolder, $"recognition-{name}.png"));
            }
        }

        return last!;
    }
}
