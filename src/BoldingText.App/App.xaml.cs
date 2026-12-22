using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using BoldingText.App.Interop;
using BoldingText.App.Overlay;
using BoldingText.Core;
using BoldingText.Core.Settings;

namespace BoldingText.App;

/// <summary>
/// Keeps everything together: the settings, the shortcut, the symbol in the notification area and the windows. The app
/// runs until "Quit" is chosen, whether or not a window is open.
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "OnExit cleans up.")]
public partial class App : Application
{
    private const string InstanceName = @"Local\BoldingText.Instance";
    private const string ShowName = @"Local\BoldingText.ShowSettings";

    private Mutex? _instance;
    private EventWaitHandle? _show;
    private RegisteredWaitHandle? _showWait;
    private SettingsFile? _file;
    private AppSettings _settings = AppSettings.Default;
    private EffectController? _effect;
    private GlobalHotkey? _hotkey;
    private TrayIcon? _tray;
    private SettingsWindow? _settingsWindow;
    private TestWindow? _sampleWindow;
    private bool _hasToldAboutTray;
    private bool _isQuitting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        bool isFirst;
        try
        {
            _show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName);
            _instance = new Mutex(false, InstanceName, out isFirst);
        }
        catch (UnauthorizedAccessException)
        {
            // It runs already as administrator, and this one may not talk to it.
            Shutdown();
            return;
        }

        if (!isFirst)
        {
            // It runs already, perhaps with its symbol out of sight. Show its settings instead of starting twice.
            const int anyProcess = -1;
            NativeMethods.AllowSetForegroundWindow(anyProcess);
            _show.Set();
            Shutdown();
            return;
        }

        _showWait = ThreadPool.RegisterWaitForSingleObject(
            _show, (_, _) => Dispatcher.BeginInvoke(ShowSettings), null, Timeout.Infinite, executeOnlyOnce: false);

        _file = new SettingsFile(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductInfo.DisplayName, "settings.json"));
        _settings = _file.Load();
        _effect = new EffectController(_settings);
        _hotkey = new GlobalHotkey(_settings.Shortcut, _effect.Toggle);
        _tray = new TrayIcon(() => _effect.SetEnabled(!_effect.IsEnabled), ShowSettings, Quit);
        _effect.Changed += (_, _) => _tray?.Update(_effect.IsEnabled);
        ShowSettings();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _showWait?.Unregister(null);
        _sampleWindow?.Close();
        _hotkey?.Dispose();
        _effect?.Dispose();
        _tray?.Dispose();
        _show?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _isQuitting = true;
        base.OnSessionEnding(e);
    }

    private void Quit()
    {
        _isQuitting = true;
        Shutdown();
    }

    private void ShowSettings()
    {
        if (_effect is null || _isQuitting)
        {
            return;
        }

        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(_settings, _effect, _hotkey is { IsRegistered: true });
            _settingsWindow.SettingsChanged += OnSettingsChanged;
            _settingsWindow.SampleRequested += (_, _) => ShowSample();
            _settingsWindow.QuitRequested += (_, _) => Quit();
            _settingsWindow.TryChangeShortcut = TryChangeShortcut;
            _settingsWindow.Closed += (_, _) =>
            {
                _settingsWindow = null;
                TellAboutTray();
            };
            _settingsWindow.Show();
        }

        if (_settingsWindow.WindowState == WindowState.Minimized)
        {
            _settingsWindow.WindowState = WindowState.Normal;
        }

        _settingsWindow.Activate();
    }

    private void TellAboutTray()
    {
        if (!_hasToldAboutTray && !_isQuitting)
        {
            _hasToldAboutTray = true;
            NoticeWindow.Show(
                $"{ProductInfo.DisplayName} keeps running. Its symbol is in the notification area of the taskbar.", null);
        }
    }

    private void ShowSample()
    {
        if (_sampleWindow is null)
        {
            _sampleWindow = new TestWindow(_settings);
            _sampleWindow.Closed += (_, _) =>
            {
                _sampleWindow = null;
                if (_effect is not null)
                {
                    _effect.SampleWindow = null;
                }
            };
            _sampleWindow.Show();
            _effect!.SampleWindow = (new WindowInteropHelper(_sampleWindow).Handle, _sampleWindow.Toggle);
        }

        _sampleWindow.Activate();
    }

    private void OnSettingsChanged(object? sender, AppSettings settings)
    {
        _settings = settings;
        _effect?.Configure(settings);
        _sampleWindow?.Configure(settings);
        _settingsWindow?.TellSaved(_file?.Save(settings) == true);
    }

    /// <summary>Takes the new shortcut only if no other program has it. Otherwise the old one stays.</summary>
    private bool TryChangeShortcut(Shortcut shortcut)
    {
        if (_effect is null)
        {
            return false;
        }

        // Registering the shortcut in use a second time would fail because of ourselves.
        if (_hotkey is { IsRegistered: true } && _hotkey.Shortcut == shortcut)
        {
            return true;
        }

        var next = new GlobalHotkey(shortcut, _effect.Toggle);
        if (!next.IsRegistered)
        {
            next.Dispose();
            return false;
        }

        _hotkey?.Dispose();
        _hotkey = next;
        return true;
    }
}
