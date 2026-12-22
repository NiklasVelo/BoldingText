using System.Windows.Automation;
using BoldingText.Core.Geometry;
using BoldingText.Core.Targets;
using Condition = System.Windows.Automation.Condition;
using UiAutomation = System.Windows.Automation.Automation;

namespace BoldingText.App.Automation;

/// <param name="Page">The element, or null if there is none.</param>
/// <param name="IsFirst">Whether it is the first page of the window, see <see cref="PageFinder.IsStillInFront"/>.</param>
/// <param name="HasPasswordField">Whether a password field was passed over; only looked for if there is no page.</param>
internal sealed record PageSearchResult(UiaPage? Page, bool IsFirst, bool HasPasswordField);

/// <summary>Finds the text element of a window. Never use it on a UI thread.</summary>
internal static class PageFinder
{
    private static readonly Condition ReadablePage = new AndCondition(
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document),
        new PropertyCondition(AutomationElement.IsTextPatternAvailableProperty, true),
        new PropertyCondition(AutomationElement.IsOffscreenProperty, false));

    private static readonly Condition ReadableField = new AndCondition(
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
        new PropertyCondition(AutomationElement.IsTextPatternAvailableProperty, true),
        new PropertyCondition(AutomationElement.IsPasswordProperty, false),
        new PropertyCondition(AutomationElement.IsOffscreenProperty, false));

    /// <param name="window">The window.</param>
    /// <param name="acceptFields">
    /// Whether an input field will do. While a browser is still preparing its page, only its address bar can be found.
    /// </param>
    public static PageSearchResult Find(nint window, bool acceptFields)
    {
        var root = AutomationElement.FromHandle(window);
        var first = root.FindFirst(TreeScope.Descendants, ReadablePage);
        var candidates = new List<(AutomationElement Element, bool HasFocus)>();
        candidates.AddRange(FindFocused(window).Select(element => (element, true)));
        if (first is not null)
        {
            candidates.Add((first, false));
        }

        if (candidates.Count == 0 && acceptFields
            && root.FindFirst(TreeScope.Descendants, ReadableField) is { } field)
        {
            candidates.Add((field, false));
        }

        var facts = candidates.Select(candidate => Describe(candidate.Element, candidate.HasFocus)).ToList();
        var choice = TargetChooser.Choose(facts);
        if (choice >= 0 && (acceptFields || facts[choice].Kind == ElementKind.Document))
        {
            var chosen = candidates[choice].Element;
            return new PageSearchResult(
                new UiaPage(chosen, window), first is not null && UiAutomation.Compare(first, chosen), false);
        }

        var hasPassword = root.FindFirst(
            TreeScope.Descendants, new PropertyCondition(AutomationElement.IsPasswordProperty, true)) is not null;
        return new PageSearchResult(null, false, hasPassword);
    }

    /// <summary>
    /// Whether the window still shows the page. Browsers can keep the page of a background tab without telling that it
    /// is hidden.
    /// </summary>
    public static bool IsStillInFront(nint window, UiaPage page) =>
        AutomationElement.FromHandle(window).FindFirst(TreeScope.Descendants, ReadablePage) is { } first
        && UiAutomation.Compare(first, page.Element);

    /// <summary>The focused field and the outermost page around the focus; empty if the focus is in another window.</summary>
    private static List<AutomationElement> FindFocused(nint window)
    {
        AutomationElement? field = null;
        AutomationElement? page = null;
        try
        {
            var element = AutomationElement.FocusedElement;
            for (var depth = 0; element is not null && depth < 100; depth++)
            {
                var type = element.Current.ControlType;
                if (type == ControlType.Document)
                {
                    page = element;
                }
                else if (depth == 0 && type == ControlType.Edit)
                {
                    field = element;
                }

                if (element.Current.NativeWindowHandle == (int)window)
                {
                    return [.. new[] { page, field }.OfType<AutomationElement>()];
                }

                element = TreeWalker.ControlViewWalker.GetParent(element);
            }
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException)
        {
            // The focus moved on meanwhile.
        }

        return [];
    }

    private static ElementFacts Describe(AutomationElement element, bool hasFocus)
    {
        var type = element.Current.ControlType;
        var bounds = element.Current.BoundingRectangle;
        return new ElementFacts(
            type == ControlType.Document ? ElementKind.Document : type == ControlType.Edit ? ElementKind.Edit : ElementKind.Other,
            element.GetCurrentPropertyValue(AutomationElement.IsTextPatternAvailableProperty) is true,
            element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, ignoreDefaultValue: true) as bool?,
            element.Current.IsOffscreen,
            bounds.IsEmpty ? default : new PixelRect(bounds.Left, bounds.Top, bounds.Width, bounds.Height),
            hasFocus);
    }
}
