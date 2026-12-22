using System.Diagnostics;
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

    private readonly Process _process;
    private readonly Log _log;
    private readonly string _outputFolder;
    private nint _window;
    private nint _settingsWindow;
    private AutomationElement? _root;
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

    /// <summary>Waits for the settings, and opens the sample text from there.</summary>
    public void WaitForWindow(TimeSpan timeout)
    {
        WaitForSettings(timeout);
        Invoke("SampleButton");
        WaitUntil("the test window opens", TimeSpan.FromSeconds(15), () =>
        {
            _window = FindWindow("SampleWindow");
            _root = _window == 0 ? null : AutomationElement.FromHandle(_window);
            return Find("SampleText") is not null;
        });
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

    /// <summary>Puts the window where nothing covers it and all of it is on the screen.</summary>
    public void MoveToFront()
    {
        NativeMethods.MoveToFront(_window, 20, 20);
        var bounds = GetBounds(_window);
        var screen = ScreenSize;
        if (bounds.Right > screen.Width || bounds.Bottom > screen.Height)
        {
            throw new StartTestException($"The screen ({screen.Width} x {screen.Height}) is too small for the window.");
        }
    }

    /// <summary>Lets other windows cover the window again.</summary>
    public void ReleaseFromFront() => NativeMethods.ReleaseFromFront(_window);

    public nint Window => _window;

    public nint SettingsHandle => _settingsWindow;

    /// <summary>What the app says about other programs' windows.</summary>
    public string PageStatus => FindSetting("EffectStatus")?.Current.Name ?? string.Empty;

    /// <summary>Numbers about the last capture.</summary>
    public string PageDetails => FindSetting("EffectStatus")?.Current.HelpText ?? string.Empty;

    /// <summary>The overlay above another program's window, or 0. The one above the test window belongs to that.</summary>
    public nint FindPageOverlay()
    {
        const long wanted = WsExLayered | WsExTransparent | WsExNoActivate;
        var found = GetVisibleWindows(_process.Id).Where(window =>
            window != _window
            && GetOwner(window) != _window
            && GetTitle(window).Length == 0
            && (GetExtendedStyle(window) & wanted) == wanted).ToList();
        return found.Count <= 1
            ? found.FirstOrDefault()
            : throw new StartTestException($"Expected one overlay window, found {found.Count}.");
    }

    /// <summary>Presses the shortcut for an area and draws it with the mouse.</summary>
    public void SelectRegion(NativeRect area)
    {
        PressRegionShortcut();
        WaitUntil("the app lets the user draw an area", TimeSpan.FromSeconds(5), IsSelectingRegion);
        Drag(area);
        WaitUntil("drawing the area is over", TimeSpan.FromSeconds(5), () => !IsSelectingRegion());
    }

    /// <summary>Ctrl+Shift+F10: draws an area, or lifts it.</summary>
    public static void PressRegionShortcut() => PressKeys(0x11, 0x10, 0x79);

    /// <summary>After a failure, a selected area would keep everything later from working.</summary>
    public void LiftRegion()
    {
        if (IsSelectingRegion() || PageStatus.Contains("selected area", StringComparison.Ordinal))
        {
            PressRegionShortcut();
            Thread.Sleep(500);
            if (IsSelectingRegion())
            {
                // Another window is in front, which has no area to lift.
                PressRegionShortcut();
            }
        }
    }

    /// <summary>The message the app shows on the screen now; empty if there is none.</summary>
    public static string FindNotice() => AutomationElement.RootElement
        .FindFirst(TreeScope.Children, new PropertyCondition(AutomationElement.AutomationIdProperty, "Notice"))?
        .FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "NoticeText"))?
        .Current.Name ?? string.Empty;

    private bool IsSelectingRegion() => GetVisibleWindows(_process.Id).Exists(window => GetTitle(window) == "Choose an area");

    public void WaitForPageStatus(string start, TimeSpan timeout) => WaitUntil(
        $"the app says \"{start}\" about the window",
        timeout,
        () => PageStatus.StartsWith(start, StringComparison.Ordinal),
        DescribePageStatus);

    public string DescribePageStatus() => $"the app says \"{PageStatus}\"";

    /// <summary>Makes the window the active one by a click on a place without function.</summary>
    public void Activate()
    {
        var text = BoundsOf("StatusText");
        Click(text.Left + 4, (text.Top + text.Bottom) / 2);
        WaitUntil(
            "the test window is active", TimeSpan.FromSeconds(5), () => GetForegroundWindow() == _window, DescribeFront);
    }

    public void WaitForStatus(string start, TimeSpan timeout) => WaitUntil(
        $"the window says \"{start}\"",
        timeout,
        () => HasStatus(start),
        () => $"it says \"{Find("StatusText")?.Current.Name}\"");

    /// <summary>The window in front, without its title: that could be private.</summary>
    public static string DescribeFront() => $"in front is {Describe(GetForegroundWindow())}";

    public static string Describe(nint window) =>
        window == 0 ? "no window" : $"a window of the class {GetClass(window)} at {GetBounds(window)}";

    public bool HasStatus(string start) =>
        Find("StatusText")?.Current.Name.StartsWith(start, StringComparison.Ordinal) == true;

    public void StayAlive(TimeSpan duration)
    {
        if (_process.WaitForExit(duration))
        {
            throw Exited();
        }
    }

    /// <summary>Checks that there is one overlay, that it lies on the text and that clicks go through it.</summary>
    public void CheckOverlayWindow()
    {
        var owned = GetOwnedWindows(_window);
        if (owned.Count != 1)
        {
            throw new StartTestException($"Expected one overlay window, found {owned.Count}.");
        }

        const long wanted = WsExLayered | WsExTransparent | WsExNoActivate;
        if ((GetExtendedStyle(owned[0]) & wanted) != wanted)
        {
            throw new StartTestException("The overlay is not a transparent window that lets clicks through.");
        }

        var overlay = GetBounds(owned[0]);
        var text = BoundsOf("SampleText");
        if (Math.Abs(overlay.Left - text.Left) > 2 || Math.Abs(overlay.Top - text.Top) > 2
            || Math.Abs(overlay.Right - text.Right) > 2 || Math.Abs(overlay.Bottom - text.Bottom) > 2)
        {
            throw new StartTestException($"The overlay ({overlay}) does not lie on the text ({text}).");
        }

        CheckNotCovered(text);
    }

    public void ClickEnabledBox()
    {
        var box = BoundsOf("EnabledBox");
        Click((box.Left + box.Right) / 2, (box.Top + box.Bottom) / 2);
    }

    /// <summary>
    /// Takes a picture of the window as soon as two in a row are equal and the condition holds for the text area.
    /// The last picture is stored even if that never happens.
    /// </summary>
    /// <returns>The text area.</returns>
    public Picture TakePicture(string name, TimeSpan timeout, Func<Picture, bool>? condition = null)
    {
        var window = GetBounds(_window);
        var text = BoundsOf("SampleText");
        CheckNotCovered(text);

        Picture? whole = null;
        Picture? last = null;
        var difference = 1.0;
        try
        {
            WaitUntil($"picture \"{name}\" is steady and as expected", timeout, () =>
            {
                whole = Capture(window);

                // Without the border and the scroll bar.
                var area = whole.Crop(
                    text.Left - window.Left + 4,
                    text.Top - window.Top + 4,
                    text.Right - text.Left - 32,
                    text.Bottom - text.Top - 8);
                var previous = last;
                var steady = previous is not null && area.DifferenceTo(previous) < 0.0005;
                last = area;
                difference = previous is null ? 1 : area.DifferenceTo(previous);
                return steady && condition?.Invoke(area) != false;
            },
            () => FormattableString.Invariant(
                $"the last two pictures differ in {difference:P2} (steady is below 0.05 %), ink {last?.Ink():P2}"));
        }
        finally
        {
            if (whole is not null)
            {
                Save(whole, Path.Combine(_outputFolder, name + ".png"));
            }
        }

        return last!;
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
            if (_window != 0 && !_process.HasExited)
            {
                Save(Capture(GetBounds(_window)), Path.Combine(_outputFolder, "failure.png"));
                _log.Write($"The window says \"{Find("StatusText")?.Current.Name}\"");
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

    private void CheckNotCovered(NativeRect area)
    {
        foreach (var x in new[] { area.Left + 10, (area.Left + area.Right) / 2, area.Right - 10 })
        {
            foreach (var y in new[] { area.Top + 10, (area.Top + area.Bottom) / 2, area.Bottom - 10 })
            {
                if (GetWindowAt(x, y) != _window)
                {
                    throw new StartTestException($"At {x}, {y}, a click would not reach the test window.");
                }
            }
        }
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

    private AutomationElement? Find(string automationId) => _root?.FindFirst(
        TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, automationId));

    private NativeRect BoundsOf(string automationId)
    {
        var bounds = Find(automationId)?.Current.BoundingRectangle
            ?? throw new StartTestException($"The window has no element \"{automationId}\".");
        return bounds.IsEmpty
            ? throw new StartTestException($"The element \"{automationId}\" is not visible.")
            : new NativeRect((int)bounds.Left, (int)bounds.Top, (int)bounds.Right, (int)bounds.Bottom);
    }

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
