using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using BoldingText.App.Overlay;
using BoldingText.Core.Formatting;
using BoldingText.Core.Settings;

namespace BoldingText.App;

/// <summary>The settings. Every change takes effect at once; there is nothing to confirm.</summary>
public partial class SettingsWindow : Window
{
    private const string PreviewText =
        "This is what emphasised text looks like. The longer and bolder the beginnings, the stronger the effect.";

    private readonly EffectController _effect;
    private AppSettings _settings;

    /// <summary>True while the window itself fills its controls.</summary>
    private bool _isFilling;

    internal SettingsWindow(AppSettings settings, EffectController effect, bool isShortcutRegistered)
    {
        _isFilling = true;
        InitializeComponent();
        _settings = settings;
        _effect = effect;
        PercentSlider.Minimum = EmphasisOptions.MinimumPercent;
        PercentSlider.Maximum = EmphasisOptions.MaximumPercent;
        PercentSlider.Value = settings.Percent;
        WeightBox.ItemsSource = AppSettings.Weights.Select(FontWeight.FromOpenTypeWeight).ToList();
        WeightBox.SelectedIndex = AppSettings.Weights.ToList().IndexOf(settings.Weight);
        ModifiersBox.ItemsSource = Enum.GetValues<ShortcutModifiers>().Select(Shortcut.Describe).ToList();
        KeyBox.ItemsSource = Shortcut.Keys;
        ScreenshotsBox.IsChecked = settings.ShowInScreenshots;
        ShowShortcut();
        _isFilling = false;

        if (!isShortcutRegistered)
        {
            SettingsMessage.Text = $"{settings.Shortcut} is used by another program. Choose another shortcut.";
        }

        UpdatePreview();
        UpdateEffect(this, EventArgs.Empty);
        effect.Changed += UpdateEffect;
        Closed += (_, _) => effect.Changed -= UpdateEffect;
    }

    internal event EventHandler<AppSettings>? SettingsChanged;

    internal event EventHandler? SampleRequested;

    internal event EventHandler? QuitRequested;

    /// <summary>Registers a shortcut; false if another program has it.</summary>
    internal Func<Shortcut, bool>? TryChangeShortcut { get; set; }

    internal void TellSaved(bool succeeded)
    {
        if (!succeeded)
        {
            SettingsMessage.Text = "The settings could not be saved. They apply until the app ends.";
        }
    }

    // Not the click: screen readers switch the box without one.
    private void OnEffectChanged(object sender, RoutedEventArgs e)
    {
        if (!_isFilling)
        {
            _effect.SetEnabled(EffectBox.IsChecked == true);
        }
    }

    private void OnSampleClick(object sender, RoutedEventArgs e) => SampleRequested?.Invoke(this, EventArgs.Empty);

    private void OnQuitClick(object sender, RoutedEventArgs e) => QuitRequested?.Invoke(this, EventArgs.Empty);

    private void OnLookChanged(object sender, RoutedEventArgs e)
    {
        if (!_isFilling)
        {
            Apply(_settings with
            {
                Percent = (int)Math.Round(PercentSlider.Value),
                Weight = AppSettings.Weights[Math.Max(0, WeightBox.SelectedIndex)],
                ShowInScreenshots = ScreenshotsBox.IsChecked == true,
            });
        }
    }

    private void OnShortcutChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isFilling || ModifiersBox.SelectedIndex < 0 || KeyBox.SelectedItem is not string key)
        {
            return;
        }

        var wanted = new Shortcut((ShortcutModifiers)ModifiersBox.SelectedIndex, key);
        if (TryChangeShortcut?.Invoke(wanted) == true)
        {
            Apply(_settings with { Shortcut = wanted });
            return;
        }

        SettingsMessage.Text = $"{wanted} is used by another program. {_settings.Shortcut} stays.";
        _isFilling = true;
        ShowShortcut();
        _isFilling = false;
    }

    private void Apply(AppSettings settings)
    {
        _settings = settings;
        SettingsMessage.Text = string.Empty;
        UpdatePreview();
        SettingsChanged?.Invoke(this, settings);
    }

    private void ShowShortcut()
    {
        ModifiersBox.SelectedIndex = (int)_settings.Shortcut.Modifiers;
        KeyBox.SelectedItem = _settings.Shortcut.Key;
    }

    private void UpdateEffect(object? sender, EventArgs e)
    {
        var wasFilling = _isFilling;
        _isFilling = true;
        EffectBox.IsChecked = _effect.IsEnabled;
        _isFilling = wasFilling;
        EffectStatus.Text = _effect.Status;
        AutomationProperties.SetHelpText(EffectStatus, _effect.Details);
    }

    private void UpdatePreview()
    {
        Preview.Inlines.Clear();
        var weight = FontWeight.FromOpenTypeWeight(_settings.Weight);
        var position = 0;
        foreach (var word in WordEmphasizer.Analyze(PreviewText, _settings.Emphasis))
        {
            Preview.Inlines.Add(new Run(PreviewText[position..word.Start]));
            position = word.Start + word.EmphasisLength;
            Preview.Inlines.Add(new Run(PreviewText[word.Start..position]) { FontWeight = weight });
        }

        Preview.Inlines.Add(new Run(PreviewText[position..]));
    }
}
