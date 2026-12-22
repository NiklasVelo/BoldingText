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
    private AutomationElement? _root;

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

    public void WaitForWindow(TimeSpan timeout)
    {
        WaitUntil("the test window opens", timeout, () =>
        {
            _process.Refresh();
            _window = _process.MainWindowHandle;
            if (_window == 0)
            {
                return false;
            }

            _root = AutomationElement.FromHandle(_window);
            return Find("SampleText") is not null;
        });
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

    /// <summary>What the app says about other programs' windows.</summary>
    public string PageStatus => Find("PageStatusText")?.Current.Name.Replace("Other programs: ", string.Empty, StringComparison.Ordinal) ?? string.Empty;

    /// <summary>Numbers about the last capture.</summary>
    public string PageDetails => Find("PageStatusText")?.Current.HelpText ?? string.Empty;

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

    public void WaitForPageStatus(string start, TimeSpan timeout) => WaitUntil(
        $"the app says \"{start}\" about the window",
        timeout,
        () => PageStatus.StartsWith(start, StringComparison.Ordinal),
        DescribePageStatus);

    public string DescribePageStatus() => $"the app says \"{PageStatus}\" ({(PageDetails is { Length: > 0 } text ? text : "no numbers")})";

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

    public void CloseAndCheckExit(TimeSpan timeout)
    {
        if (!_process.CloseMainWindow())
        {
            throw new StartTestException("The window could not be asked to close.");
        }

        if (!_process.WaitForExit(timeout))
        {
            throw new StartTestException($"The app still runs {timeout.TotalSeconds:0} s after its window was closed.");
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
