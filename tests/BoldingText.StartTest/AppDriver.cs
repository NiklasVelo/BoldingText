using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static BoldingText.StartTest.NativeMethods;

namespace BoldingText.StartTest;

/// <summary>Starts the app and uses it from outside, the way a person would. The app does not know it is tested.</summary>
internal sealed class AppDriver : IDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// If this much time passes between two questions, the app can have left its overlays out and shown them again meanwhile.
    /// </summary>
    private static readonly TimeSpan HeldUp = TimeSpan.FromMilliseconds(50);

    private readonly Process _process;
    private readonly Log _log;
    private readonly string _outputFolder;
    private int _failures;
    private nint _settingsWindow;
    private AutomationElement? _settings;

    public AppDriver(string executable, string outputFolder, Log log)
    {
        _log = log;
        _outputFolder = outputFolder;
        _process = new Process
        {
            StartInfo = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardError = true },
        };

        // .NET reports the exception here if the app crashes.
        _process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
            {
                _log.Write("App: " + e.Data);
            }
        };
        _process.Start();
        _process.BeginErrorReadLine();
    }

    /// <summary>Pictures of which nobody knows for certain whether the overlays were in them, because the computer was too slow.</summary>
    public int UncertainPictures { get; private set; }

    /// <summary>What the app has done so far, to be compared with later. Tells a real gap from a fault of the pictures.</summary>
    /// <remarks>Short, because the space for annotations is limited.</remarks>
    public string DescribeActivity()
    {
        var facts = PageDetails.Split('\n')
            .Select(line => line.Split(": ", 2))
            .Where(parts => parts.Length == 2)
            .DistinctBy(parts => parts[0])
            .ToDictionary(parts => parts[0], parts => parts[1]);
        return $"{Get("captures")} readings (last {Get("last capture")}), {Get("looks")} looks (last {Get("last look")}), "
            + $"words moved {Get("words moved")}, gone {Get("words gone")}, back {Get("words back")}, changes {Get("changes on screen")}, "
            + $"overlay raised {Get("overlay put back in place")}, uncertain pictures {UncertainPictures}";

        string Get(string name) => facts.GetValueOrDefault(name, "unknown");
    }

    /// <summary>
    /// When and why the app has put the overlay of the window in front in order since a moment, in milliseconds after it.
    /// </summary>
    /// <param name="since">From <see cref="Stopwatch.GetTimestamp"/>. This clock is the same for all programs.</param>
    public string DescribePlacements(long since)
    {
        var start = since * 1000.0 / Stopwatch.Frequency;
        var placements = GetDetail("overlay placed").Split(", ")
            .Select(entry => entry.Split(' '))
            .Where(parts => parts.Length == 2 && double.TryParse(parts[0], CultureInfo.InvariantCulture, out _))
            .Select(parts => (Time: double.Parse(parts[0], CultureInfo.InvariantCulture) - start, Reason: parts[1]))
            .Where(placement => placement.Time >= 0)
            .Select(placement => FormattableString.Invariant($"{placement.Reason} at {placement.Time:0} ms"))
            .ToList();
        return placements.Count == 0 ? "never" : string.Join(", ", placements);
    }

    /// <summary>Opens the sample text from the settings.</summary>
    public nint OpenSample()
    {
        Invoke("SampleButton");
        nint window = 0;
        WaitUntil("the sample text opens", TimeSpan.FromSeconds(15), () => (window = FindWindow("SampleWindow")) != 0);
        return window;
    }

    public void WaitForSettings(TimeSpan timeout) => WaitUntil("the settings open", timeout, () =>
    {
        _settingsWindow = FindWindow("SettingsWindow");
        _settings = _settingsWindow == 0 ? null : AutomationElement.FromHandle(_settingsWindow);
        return FindSetting("EffectStatus") is not null;
    });

    /// <summary>What the settings say about the last change; empty if there is nothing to say.</summary>
    public string SettingsMessage => FindSetting("SettingsMessage")?.Current.Name ?? string.Empty;

    /// <summary>Switches the emphasis in other programs with the check box in the settings.</summary>
    public void SetEffect(bool enabled)
    {
        var box = (TogglePattern)Setting("EffectBox").GetCurrentPattern(TogglePattern.Pattern);
        if ((box.Current.ToggleState == ToggleState.On) != enabled)
        {
            box.Toggle();
        }

        if (!enabled)
        {
            WaitForPageStatus("Off.", TimeSpan.FromSeconds(5));
        }
    }

    /// <summary>
    /// Whether screenshots show the emphasis. The test needs that to see what people see, except for the part that checks the
    /// usual case.
    /// </summary>
    public void ShowInScreenshots(bool show)
    {
        var box = (TogglePattern)Setting("ScreenshotsBox").GetCurrentPattern(TogglePattern.Pattern);
        if ((box.Current.ToggleState == ToggleState.On) != show)
        {
            box.Toggle();
        }
    }

    /// <summary>
    /// Copies a part of the screen as people see it. The app leaves its overlays out of pictures for the moments in which it
    /// takes its own; such a picture would show a gap that nobody has seen. So it is taken again.
    /// </summary>
    /// <remarks>
    /// The app leaves them out for at least one whole picture of the screen. Asking only before and after would miss that if
    /// all of it lies in between, so it is asked after each picture. If this program itself was held up for longer, nobody
    /// knows, and the picture is taken again, too.
    /// </remarks>
    public Picture Capture(NativeRect area)
    {
        Picture? uncertain = null;
        var held = 0;
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var overlays = FindOverlays();
            var isSteady = true;
            var clock = Stopwatch.StartNew();
            if (AreShown())
            {
                // The change can still be on its way to the screen.
                WaitForNextPicture();
                if (AreShown())
                {
                    WaitForNextPicture();
                    if (AreShown())
                    {
                        var picture = CaptureScreen(area);
                        if (AreShown())
                        {
                            if (isSteady)
                            {
                                return picture;
                            }

                            uncertain = picture;
                            if (++held == 3)
                            {
                                break;
                            }
                        }
                    }
                }
            }

            bool AreShown()
            {
                isSteady &= clock.Elapsed < HeldUp;
                var shown = !overlays.Exists(IsLeftOutOfPictures);
                clock.Restart();
                return shown;
            }

            Thread.Sleep(2);
        }

        if (uncertain is not null)
        {
            UncertainPictures++;
            return uncertain;
        }

        throw new StartTestException("There was no moment in which a picture could show the overlays.");
    }

    /// <summary>Takes pictures one after the other, as fast as possible.</summary>
    /// <param name="area">Asked for each picture.</param>
    /// <param name="duration">How long.</param>
    /// <param name="act">Done between the pictures, with the time since the beginning.</param>
    /// <param name="observe">
    /// Asked directly before and after each picture; becomes its <see cref="Picture.Circumstances"/>.
    /// </param>
    public List<(TimeSpan Time, Picture Picture)> Film(
        Func<NativeRect> area, TimeSpan duration, Action<TimeSpan>? act = null, Func<string>? observe = null)
    {
        var frames = new List<(TimeSpan, Picture)>();
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < duration)
        {
            act?.Invoke(clock.Elapsed);
            var (begin, before) = (clock.Elapsed, observe?.Invoke());
            var picture = Capture(area());
            var end = clock.Elapsed;
            if (observe is not null)
            {
                picture = picture with
                {
                    Circumstances = FormattableString.Invariant(
                        $"overlay {before} at {begin.TotalMilliseconds:0} ms, {observe()} at {clock.Elapsed.TotalMilliseconds:0} ms"),
                };
            }

            frames.Add((end, picture));
        }

        return frames;
    }

    public void SetPercent(int percent) =>
        ((RangeValuePattern)Setting("PercentSlider").GetCurrentPattern(RangeValuePattern.Pattern)).SetValue(percent);

    public void ChooseShortcutKey(string key) => Choose("KeyBox", key);

    /// <param name="name">SemiBold, Bold or Black.</param>
    public void ChooseWeight(string name) => Choose("WeightBox", name);

    /// <summary>A fact from the app's report about its last capture; "unknown" if it is not there.</summary>
    public string GetDetail(string name) => PageDetails.Split('\n')
        .FirstOrDefault(line => line.StartsWith(name + ": ", StringComparison.Ordinal))?[(name.Length + 2)..].Trim() ?? "unknown";

    /// <summary>Chooses from a list as with a screen reader: open the list, select, close it.</summary>
    private void Choose(string automationId, string key)
    {
        var box = Setting(automationId);
        var list = (ExpandCollapsePattern)box.GetCurrentPattern(ExpandCollapsePattern.Pattern);
        list.Expand();
        AutomationElement? item = null;
        WaitUntil($"the list has {key}", TimeSpan.FromSeconds(5), () =>
            (item = box.FindFirst(TreeScope.Descendants, new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem),
                new PropertyCondition(AutomationElement.NameProperty, key)))) is not null);
        ((SelectionItemPattern)item!.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
        list.Collapse();
    }

    /// <summary>The number in a fact from the report, or -1.</summary>
    public int GetNumber(string name) => int.TryParse(GetDetail(name), CultureInfo.InvariantCulture, out var number) ? number : -1;

    public string ShortcutKey =>
        ((SelectionPattern)Setting("KeyBox").GetCurrentPattern(SelectionPattern.Pattern)).Current.GetSelection()
            .FirstOrDefault()?.Current.Name ?? string.Empty;

    /// <summary>Processor time the app has used since it started.</summary>
    public TimeSpan ProcessorTime
    {
        get
        {
            _process.Refresh();
            return _process.TotalProcessorTime;
        }
    }

    /// <summary>
    /// Closes the settings and starts the exe once more: the app has to go on without a window, and the second start has
    /// to show the settings of the first instead of starting another one.
    /// </summary>
    public void CloseSettingsAndStartAgain()
    {
        NativeMethods.Close(_settingsWindow);
        WaitUntil("the settings are closed", TimeSpan.FromSeconds(5), () => FindWindow("SettingsWindow") == 0);
        StayAlive(TimeSpan.FromSeconds(2));

        using var second = Process.Start(new ProcessStartInfo(_process.StartInfo.FileName) { UseShellExecute = false })!;
        if (!second.WaitForExit(TimeSpan.FromSeconds(30)) || second.ExitCode != 0)
        {
            second.Kill();
            throw new StartTestException("Starting the app a second time did not end by itself with exit code 0.");
        }

        WaitForSettings(TimeSpan.FromSeconds(10));
    }

    public nint SettingsHandle => _settingsWindow;

    /// <summary>What the app says about the window in front and all others.</summary>
    public string PageStatus => FindSetting("EffectStatus")?.Current.Name ?? string.Empty;

    /// <summary>Numbers about the last capture.</summary>
    public string PageDetails => FindSetting("EffectStatus")?.Current.HelpText ?? string.Empty;

    /// <summary>All overlays of the app that can be seen, also those without a word.</summary>
    public List<nint> FindOverlays()
    {
        const long wanted = WsExLayered | WsExTransparent | WsExNoActivate;
        return [.. GetVisibleWindows(_process.Id).Where(window =>
            GetTitle(window).Length == 0 && (GetExtendedStyle(window) & wanted) == wanted)];
    }

    /// <summary>The overlay directly above a window, or 0.</summary>
    public nint FindOverlay(nint window) =>
        GetVisibleWindowsAbove(window).FirstOrDefault() is var above && FindOverlays().Contains(above) ? above : 0;

    /// <summary>The message the app shows on the screen now; empty if there is none.</summary>
    public static string FindNotice() => AutomationElement.RootElement
        .FindFirst(TreeScope.Children, new PropertyCondition(AutomationElement.AutomationIdProperty, "Notice"))?
        .FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "NoticeText"))?
        .Current.Name ?? string.Empty;

    public void WaitForPageStatus(string start, TimeSpan timeout) => WaitUntil(
        $"the app says \"{start}\" about the window",
        timeout,
        () => PageStatus.StartsWith(start, StringComparison.Ordinal),
        DescribePageStatus);

    public string DescribePageStatus() => $"the app says \"{PageStatus}\"";

    /// <summary>The window in front, without its title: that could be private.</summary>
    public static string DescribeFront() => $"in front is {Describe(GetForegroundWindow())}";

    public static string Describe(nint window) =>
        window == 0 ? "no window" : $"a window of the class {GetClass(window)} at {GetBounds(window)}";

    public void StayAlive(TimeSpan duration)
    {
        if (_process.WaitForExit(duration))
        {
            throw Exited();
        }
    }

    public void QuitAndCheckExit(TimeSpan timeout)
    {
        Invoke("QuitButton");

        if (!_process.WaitForExit(timeout))
        {
            throw new StartTestException($"The app still runs {timeout.TotalSeconds:0} s after \"Quit\".");
        }

        // Without a time limit, this also waits for the rest of the error output.
        _process.WaitForExit();
        if (_process.ExitCode != 0)
        {
            throw Exited();
        }
    }

    /// <summary>Stores what the window shows and says now, to help find the cause of a failure.</summary>
    public void RecordFailure()
    {
        try
        {
            if (!_process.HasExited)
            {
                var (width, height) = ScreenSize;
                Save(CaptureScreen(new NativeRect(0, 0, width, height)), Path.Combine(_outputFolder, $"failure-{++_failures}.png"));
                _log.Write($"The app says \"{PageStatus}\"\n{PageDetails}");
            }
        }
#pragma warning disable CA1031 // The original failure must be reported in any case.
        catch (Exception e)
#pragma warning restore CA1031
        {
            _log.Write("The failure could not be recorded: " + e.Message);
        }
    }

    /// <summary>Ends the app the hard way if it is still running. Safe to call from any thread.</summary>
    public void Kill()
    {
        try
        {
            if (!_process.HasExited)
            {
                _log.Write("The app is still running and is ended now.");
                _process.Kill(entireProcessTree: true);
                _process.WaitForExit(TimeSpan.FromSeconds(5));
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            _log.Write("The app could not be ended: " + e.Message);
        }
    }

    public void Dispose()
    {
        Kill();
        _process.Dispose();
    }

    public static void Save(Picture picture, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(
            picture.Width, picture.Height, 96, 96, PixelFormats.Bgr32, null, picture.Pixels, picture.Width * 4)));
        using var file = File.Create(path);
        encoder.Save(file);
    }

    /// <summary>A visible window of the app, or 0.</summary>
    private nint FindWindow(string automationId) => GetVisibleWindows(_process.Id).FirstOrDefault(window =>
        AutomationElement.FromHandle(window).Current.AutomationId == automationId);

    private AutomationElement? FindSetting(string automationId) => _settings?.FindFirst(
        TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, automationId));

    private AutomationElement Setting(string automationId) => FindSetting(automationId)
        ?? throw new StartTestException($"The settings have no element \"{automationId}\".");

    private void Invoke(string automationId) =>
        ((InvokePattern)Setting(automationId).GetCurrentPattern(InvokePattern.Pattern)).Invoke();

    /// <param name="what">What is expected, for the log.</param>
    /// <param name="timeout">How long to wait.</param>
    /// <param name="condition">Asked again and again.</param>
    /// <param name="describeActual">Says what is the case instead if the time is over. Must not contain screen text.</param>
    public void WaitUntil(string what, TimeSpan timeout, Func<bool> condition, Func<string>? describeActual = null)
    {
        var clock = Stopwatch.StartNew();
        string? error = null;
        while (true)
        {
            if (_process.HasExited)
            {
                throw Exited();
            }

            try
            {
                if (condition())
                {
                    _log.Write($"OK: {what}.");
                    return;
                }
            }
            catch (Exception e) when (e is ElementNotAvailableException or TimeoutException)
            {
                // The window is still being built or busy; try again.
                error = e.GetType().Name;
            }

            if (clock.Elapsed > timeout)
            {
                var actual = describeActual is null ? null : Try(describeActual);
                throw new StartTestException(
                    $"Waited {timeout.TotalSeconds:0} s in vain until {what}."
                    + (actual is null ? string.Empty : $" Actual: {actual}.")
                    + (error is null ? string.Empty : $" Last error while asking: {error}."));
            }

            Thread.Sleep(PollInterval);
        }
    }

    private static string Try(Func<string> describe)
    {
        try
        {
            return describe();
        }
#pragma warning disable CA1031 // What was expected must be reported in any case.
        catch (Exception e)
#pragma warning restore CA1031
        {
            return $"unknown ({e.GetType().Name})";
        }
    }

    private StartTestException Exited()
    {
        _process.WaitForExit(TimeSpan.FromSeconds(5));
        return new StartTestException($"The app ended by itself or with an error, exit code 0x{_process.ExitCode:X8}.");
    }
}
