using System.Diagnostics.CodeAnalysis;
using System.Windows;
using System.Windows.Input;
using BoldingText.App.Interop;
using BoldingText.App.Overlay;
using BoldingText.Core.Formatting;

namespace BoldingText.App;

/// <summary>A window with known content and look, for trying out the overlay.</summary>
[SuppressMessage("Design", "CA1001", Justification = "WPF windows are closed, not disposed; OnClosed cleans up.")]
public partial class TestWindow : Window
{
    private static readonly FontWeight[] Weights = [FontWeights.SemiBold, FontWeights.Bold, FontWeights.Black];

    private OverlayController? _controller;
    private GlobalHotkey? _hotkey;

    public TestWindow()
    {
        InitializeComponent();
        SampleText.Text = SampleTexts.All;
        PercentSlider.Minimum = EmphasisOptions.MinimumPercent;
        PercentSlider.Maximum = EmphasisOptions.MaximumPercent;
        PercentSlider.Value = EmphasisOptions.DefaultPercent;
        WeightBox.ItemsSource = Weights;
        WeightBox.SelectedItem = FontWeights.Bold;
        UpdateStatus();

        // The overlay needs a visible owner.
        ContentRendered += OnFirstRendered;
    }

    protected override void OnClosed(EventArgs e)
    {
        _hotkey?.Dispose();
        _controller?.Dispose();
        base.OnClosed(e);
    }

    private void OnFirstRendered(object? sender, EventArgs e)
    {
        ContentRendered -= OnFirstRendered;
        _hotkey = new GlobalHotkey(ModifierKeys.Control | ModifierKeys.Shift, Key.F9, Toggle);
        CreateController();
        Toggle();
    }

    private void CreateController()
    {
        var enabled = _controller?.IsEnabled ?? false;
        _controller?.Dispose();

        var element = TargetBox.SelectedIndex == 0 ? nameof(SampleText) : nameof(SamplePassword);
        _controller = new OverlayController(this, element, ReadOptions(), ReadStyle());
        _controller.StatusChanged += (_, _) => UpdateStatus();
        _controller.SetEnabled(enabled);
        UpdateStatus();
    }

    private EmphasisOptions ReadOptions() => new() { Percent = (int)PercentSlider.Value };

    private OverlayStyle ReadStyle() => new(
        SampleText.FontFamily,
        SampleText.FontSize,
        WeightBox.SelectedItem is FontWeight weight ? weight : FontWeights.Bold,
        SampleText.Foreground,
        SampleText.Background);

    private void Toggle()
    {
        _controller?.SetEnabled(!_controller.IsEnabled);
        UpdateStatus();
    }

    private void OnEnabledClick(object sender, RoutedEventArgs e) => Toggle();

    private void OnSettingsChanged(object sender, RoutedEventArgs e) => _controller?.Configure(ReadOptions(), ReadStyle());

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
        var status = (_controller?.Status ?? OverlayStatus.Off) switch
        {
            OverlayStatus.Active => "The overlay is active. Move, resize, scroll or edit the text to test it.",
            OverlayStatus.PasswordField => "This is a password field. Its content was not read.",
            OverlayStatus.NothingToShow => "No readable text found.",
            _ => EnabledBox.IsChecked == true ? "Reading the text…" : "The overlay is off.",
        };
        StatusText.Text = _hotkey is { IsRegistered: false }
            ? status + " The keyboard shortcut is used by another program; use the check box."
            : status;
    }
}
