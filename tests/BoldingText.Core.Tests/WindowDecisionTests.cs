using BoldingText.Core.Geometry;
using BoldingText.Core.Targets;
using BoldingText.Core.Tracking;

namespace BoldingText.Core.Tests;

public class TargetChooserTests
{
    private static readonly PixelRect Area = new(0, 0, 100, 100);
    private static readonly ElementFacts Page = new(ElementKind.Document, true, false, false, Area, false);
    private static readonly ElementFacts AddressBar = new(ElementKind.Edit, true, false, false, Area, true);

    [Fact]
    public void Prefers_the_page_to_a_focused_address_bar() =>
        Assert.Equal(1, TargetChooser.Choose([AddressBar, Page]));

    [Fact]
    public void Prefers_the_focused_page() =>
        Assert.Equal(1, TargetChooser.Choose([Page, Page with { HasFocus = true }, Page]));

    [Fact]
    public void Takes_an_edit_field_if_there_is_no_page() =>
        Assert.Equal(1, TargetChooser.Choose([Page with { IsOffscreen = true }, AddressBar]));

    [Fact]
    public void Never_takes_a_possible_password_field_or_something_unreadable() => Assert.Equal(-1, TargetChooser.Choose(
    [
        Page with { IsPassword = true },
        Page with { IsPassword = null },
        Page with { HasText = false },
        Page with { Bounds = default },
        Page with { Kind = ElementKind.Other, HasFocus = true },
    ]));
}

public class ToggleDecisionTests
{
    [Theory]
    [InlineData(7, false, 0, ToggleAction.Start)]
    [InlineData(7, false, 8, ToggleAction.Start)]
    [InlineData(7, false, 7, ToggleAction.Stop)]
    [InlineData(1, false, 0, ToggleAction.ToggleOwnWindow)]
    [InlineData(1, false, 7, ToggleAction.ToggleOwnWindow)]
    [InlineData(0, false, 0, ToggleAction.ReportNoWindow)]
    [InlineData(5, true, 0, ToggleAction.ReportNoWindow)]
    [InlineData(5, true, 7, ToggleAction.Stop)]
    public void Depends_on_the_window_in_front(int active, bool isShell, int current, ToggleAction expected) =>
        Assert.Equal(expected, ToggleDecision.Decide(active, isShell, own: 1, current));
}

public class FollowDecisionTests
{
    private static readonly FrontWindow Other = new(7, 7, IsOwn: false, IsShell: false, IsShown: true);

    [Fact]
    public void Follows_to_another_program()
    {
        Assert.True(FollowDecision.ShouldMoveTo(true, Other, current: 0));
        Assert.True(FollowDecision.ShouldMoveTo(true, Other, current: 8));
    }

    [Fact]
    public void Stays_where_it_is_if_there_is_no_reason_to_move()
    {
        Assert.False(FollowDecision.ShouldMoveTo(false, Other, current: 8));
        Assert.False(FollowDecision.ShouldMoveTo(true, Other, current: 7));
        Assert.False(FollowDecision.ShouldMoveTo(true, Other with { IsOwn = true }, current: 8));
        Assert.False(FollowDecision.ShouldMoveTo(true, Other with { IsShell = true }, current: 8));
        Assert.False(FollowDecision.ShouldMoveTo(true, Other with { IsShown = false }, current: 8));
        Assert.False(FollowDecision.ShouldMoveTo(true, default, current: 8));
    }

    [Fact]
    public void Stays_while_a_dialog_of_the_window_is_in_front() =>
        Assert.False(FollowDecision.ShouldMoveTo(true, Other with { RootOwner = 8 }, current: 8));
}

public class StackingTests
{
    private const int Overlay = 99;

    private static StackedWindow Window(int handle, bool visible = true, PixelRect bounds = default) =>
        new(handle, visible, bounds);

    [Fact]
    public void Overlay_has_to_be_the_first_visible_window_above_the_target()
    {
        Assert.True(Stacking.IsInPlace([Window(Overlay), Window(1)], Overlay));
        Assert.True(Stacking.IsInPlace([Window(1, visible: false), Window(Overlay)], Overlay));
        Assert.False(Stacking.IsInPlace([Window(1), Window(Overlay)], Overlay));
        Assert.False(Stacking.IsInPlace([Window(1), Window(2)], Overlay));
        Assert.False(Stacking.IsInPlace([], Overlay));
    }

    [Fact]
    public void Covered_areas_come_from_visible_windows_other_than_the_overlay()
    {
        var page = new PixelRect(0, 0, 100, 100);
        StackedWindow[] above =
        [
            Window(Overlay, bounds: page),
            Window(1, bounds: new PixelRect(50, 50, 200, 200)),
            Window(2, visible: false, bounds: page),
            Window(3, bounds: new PixelRect(500, 0, 10, 10)),
        ];
        Assert.Equal([new PixelRect(50, 50, 50, 50)], Stacking.FindCovered(above, Overlay, page));
        Assert.Equal([above[1]], Stacking.FindCovering(above, Overlay, page));
    }

    [Fact]
    public void An_overlay_above_another_window_covers_nothing()
    {
        // The sample window covers the right half. Its own overlay is switched off, but still open where the sample window
        // was before: on the left half.
        var page = new PixelRect(90, 70, 900, 640);
        var sample = Window(1, bounds: new PixelRect(528, 101, 560, 420));
        var itsOverlay = Window(2, bounds: new PixelRect(44, 108, 772, 417)) with { IsOverlay = true };
        StackedWindow[] above = [Window(Overlay, bounds: page), sample, itsOverlay];

        Assert.Equal([sample], Stacking.FindCovering(above, Overlay, page));
        Assert.Equal([new PixelRect(528, 101, 462, 420)], Stacking.FindCovered(above, Overlay, page));
    }

    [Fact]
    public void Only_what_becomes_visible_matters()
    {
        PixelRect[] before = [new(10, 10, 20, 20)];
        Assert.False(Stacking.IsUncovered(before, before));
        Assert.False(Stacking.IsUncovered([], before));
        Assert.False(Stacking.IsUncovered(before, [new PixelRect(0, 0, 90, 90)]));
        Assert.True(Stacking.IsUncovered(before, []));
        Assert.True(Stacking.IsUncovered(before, [new PixelRect(15, 10, 20, 20)]));
    }

    [Fact]
    public void Slow_programs_are_checked_less_often()
    {
        var minimum = TimeSpan.FromMilliseconds(75);
        Assert.Equal(minimum, CheckPacing.RestAfter(TimeSpan.FromMilliseconds(2), minimum));
        Assert.Equal(TimeSpan.FromMilliseconds(1800), CheckPacing.RestAfter(TimeSpan.FromMilliseconds(200), minimum));
    }
}
