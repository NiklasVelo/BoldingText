using System.Windows.Automation;
using BoldingText.Core.Capture;
using BoldingText.Core.Geometry;
using BoldingText.Core.Recognition;
using Condition = System.Windows.Automation.Condition;
using UiAutomation = System.Windows.Automation.Automation;

namespace BoldingText.App.Recognition;

/// <summary>
/// Asks a window what it shows and where, before a picture of it is used for text recognition. Reads no text. Never use
/// it on a UI thread.
/// </summary>
internal static class SurfaceReader
{
    /// <summary>They show something and take no input, whatever they answer about passwords; many answer nothing.</summary>
    private static readonly HashSet<ControlType> Displays =
    [
        ControlType.Text, ControlType.Image, ControlType.Hyperlink, ControlType.Button, ControlType.SplitButton,
        ControlType.CheckBox, ControlType.RadioButton, ControlType.ListItem, ControlType.TreeItem, ControlType.DataItem,
        ControlType.HeaderItem, ControlType.TabItem, ControlType.MenuItem, ControlType.ToolTip,
    ];

    private static readonly HashSet<ControlType> Inputs = [ControlType.Edit, ControlType.ComboBox, ControlType.Spinner];

    public static SurfaceMap Read(nint window, PixelRect view, ReadBudget budget)
    {
        // The raw view leaves nothing out.
        var request = new CacheRequest { TreeFilter = UiAutomation.RawViewCondition };
        request.Add(AutomationElement.IsPasswordProperty);
        request.Add(AutomationElement.IsOffscreenProperty);
        request.Add(AutomationElement.ControlTypeProperty);
        request.Add(AutomationElement.BoundingRectangleProperty);
        using (request.Activate())
        {
            var root = AutomationElement.FromHandle(window).GetUpdatedCache(request);
            var passwords = root.FindAll(
                TreeScope.Descendants, new PropertyCondition(AutomationElement.IsPasswordProperty, true));
            return SurfaceMap.Collect(
                root,
                Describe(root),
                view,
                parent => [.. parent.FindAll(TreeScope.Children, Condition.TrueCondition).Cast<AutomationElement>()],
                Describe,
                passwords.Cast<AutomationElement>().Select(Describe).ToList(),
                budget.Check);
        }
    }

    private static SurfaceNode Describe(AutomationElement element)
    {
        var type = element.Cached.ControlType;

        // Without the second argument, an element that does not know the property would count as "no password". An error
        // is thrown here and ends the walk.
        var answer = element.GetCachedPropertyValue(AutomationElement.IsPasswordProperty, ignoreDefaultValue: true);
        return new SurfaceNode(
            Displays.Contains(type) ? SurfaceKind.Display : Inputs.Contains(type) ? SurfaceKind.Input : SurfaceKind.Container,
            answer as bool?,
            element.Cached.IsOffscreen,
            element.Cached.BoundingRectangle is { IsEmpty: false } bounds
                ? new PixelRect(bounds.Left, bounds.Top, bounds.Width, bounds.Height)
                : default)
        {
            HasFailed = answer is not bool && answer != AutomationElement.NotSupported,
        };
    }
}
