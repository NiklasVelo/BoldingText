using System.Windows;
using BoldingText.Core.Settings;

namespace BoldingText.App;

/// <summary>A text for trying out the settings. It is emphasised like any window of another program.</summary>
public partial class TestWindow : Window
{
    internal TestWindow(Shortcut shortcut)
    {
        InitializeComponent();
        SampleText.Text = SampleTexts.All;
        TellShortcut(shortcut);
    }

    internal void TellShortcut(Shortcut shortcut) => Hint.Text = $"Move, scroll or edit this text. {shortcut} switches the emphasis on and off.";
}
