using System.Diagnostics.CodeAnalysis;
using System.Windows;
using BoldingText.App.Overlay;
using BoldingText.Core.Settings;

namespace BoldingText.App;

/// <summary>
/// A text with known look for trying out the settings. It has an overlay of its own, which the keyboard shortcut switches
/// while this window is in front.
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "WPF windows are closed, not disposed; OnClosed cleans up.")]
public partial class TestWindow : Window
{
    private OverlayController? _controller;
    private AppSettings _settings;

    internal TestWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        SampleText.Text = SampleTexts.All;
        UpdateStatus();

        // The overlay needs a visible owner.
        ContentRendered += OnFirstRendered;
    }

    protected override void OnClosed(EventArgs e)
    {
        _controller?.Dispose();
        base.OnClosed(e);
    }

    private void OnFirstRendered(object? sender, EventArgs e)
    {
        ContentRendered -= OnFirstRendered;
        CreateController();
        Toggle();
    }

    private void CreateController()
    {
        var enabled = _controller?.IsEnabled ?? false;
        _controller?.Dispose();

        var element = TargetBox.SelectedIndex == 0 ? nameof(SampleText) : nameof(SamplePassword);
        _controller = new OverlayController(this, element, _settings.Emphasis, ReadStyle());
        _controller.StatusChanged += (_, _) => UpdateStatus();
        _controller.SetEnabled(enabled);
        UpdateStatus();
    }

    private OverlayStyle ReadStyle() => new(
        SampleText.FontFamily,
        SampleText.FontSize,
        FontWeight.FromOpenTypeWeight(_settings.Weight),
        SampleText.Foreground,
        SampleText.Background);

    internal void Toggle()
    {
        _controller?.SetEnabled(!_controller.IsEnabled);
        UpdateStatus();
    }

    private void OnEnabledClick(object sender, RoutedEventArgs e) => Toggle();

    internal void Configure(AppSettings settings)
    {
        _settings = settings;
        _controller?.Configure(settings.Emphasis, ReadStyle());
    }

    private void OnTargetChanged(object sender, RoutedEventArgs e)
    {
        if (_controller is not null)
        {
            CreateController();
        }
    }

    private void UpdateStatus()
    {
        EnabledBox.IsChecked = _controller?.IsEnabled ?? false;
        StatusText.Text = (_controller?.Status ?? OverlayStatus.Off) switch
        {
            OverlayStatus.Active => "The overlay is active. Move, resize, scroll or edit the text to test it.",
            OverlayStatus.PasswordField => "This is a password field. Its content was not read.",
            OverlayStatus.NothingToShow => "No readable text found.",
            _ => EnabledBox.IsChecked == true ? "Reading the text…" : "The overlay is off.",
        };
    }
}
