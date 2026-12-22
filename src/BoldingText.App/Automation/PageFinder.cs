using System.Windows.Automation;
using BoldingText.App.Interop;
using BoldingText.Core.Geometry;
using BoldingText.Core.Targets;
using Condition = System.Windows.Automation.Condition;

namespace BoldingText.App.Automation;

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
        new PropertyCondition(AutomationElement.IsOffscreenProperty, false));

    /// <param name="window">The window.</param>
    /// <param name="acceptFields">
    /// Whether an input field will do. While a browser is still preparing its page, only its address bar can be found.
    /// </param>
    /// <returns>Null if there is no text element, or only one that takes up a small part of the window.</returns>
    public static UiaPage? Find(nint window, bool acceptFields)
    {
        var root = AutomationElement.FromHandle(window);
        var first = root.FindFirst(TreeScope.Descendants, ReadablePage);
        var candidates = new List<(AutomationElement Element, bool HasFocus)>();
        if (NativeMethods.GetForegroundWindow() == window)
        {
            candidates.AddRange(FindFocused(window).Select(element => (element, true)));
        }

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
        var choice = TargetChooser.Choose(facts, NativeMethods.GetBounds(window) ?? default);
        return choice >= 0 && (acceptFields || facts[choice].Kind == ElementKind.Document)
            ? new UiaPage(candidates[choice].Element, window)
            : null;
    }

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
            element.Current.IsOffscreen,
            bounds.IsEmpty ? default : new PixelRect(bounds.Left, bounds.Top, bounds.Width, bounds.Height),
            hasFocus);
    }
}
