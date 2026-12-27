using BoldingText.Core.Geometry;
using BoldingText.Core.Targets;
using BoldingText.Core.Tracking;

namespace BoldingText.Core.Tests;

public class TargetChooserTests
{
    private static readonly PixelRect Area = new(0, 0, 100, 100);
    private static readonly ElementFacts Page = new(ElementKind.Document, true, false, Area, false);
    private static readonly ElementFacts AddressBar = new(ElementKind.Edit, true, false, Area, true);

    [Fact]
    public void Prefers_the_page_to_a_focused_address_bar() =>
        Assert.Equal(1, TargetChooser.Choose([AddressBar, Page], Area));

    [Fact]
    public void Prefers_the_focused_page() =>
        Assert.Equal(1, TargetChooser.Choose([Page, Page with { HasFocus = true }, Page], Area));

    [Fact]
    public void Takes_an_edit_field_if_there_is_no_page() =>
        Assert.Equal(1, TargetChooser.Choose([Page with { IsOffscreen = true }, AddressBar], Area));

    [Fact]
    public void Never_takes_something_unreadable() => Assert.Equal(-1, TargetChooser.Choose(
    [
        Page with { HasText = false },
        Page with { Bounds = default },
        Page with { Kind = ElementKind.Other, HasFocus = true },
    ],
    Area));

    [Fact]
    public void A_small_field_does_not_stand_for_the_whole_window() =>
        Assert.Equal(-1, TargetChooser.Choose([AddressBar], new PixelRect(0, 0, 300, 300)));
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
    public void Above_the_first_usual_window_the_overlay_belongs_on_top()
    {
        var target = Window(5);
        var taskbar = Window(1) with { IsTopmost = true };
        Assert.True(Stacking.BelongsOnTop(target, [], Overlay));
        Assert.True(Stacking.BelongsOnTop(target, [Window(Overlay), taskbar], Overlay));
        Assert.True(Stacking.BelongsOnTop(target, [Window(2, visible: false), taskbar], Overlay));

        // It must not lie above other windows, wherever they are. A window that stays on top itself has nothing above it.
        Assert.False(Stacking.BelongsOnTop(target, [Window(Overlay), Window(2), taskbar], Overlay));
        Assert.False(Stacking.BelongsOnTop(target with { IsTopmost = true }, [], Overlay));
    }

    [Fact]
    public void Names_what_is_wrong_with_the_place_of_the_overlay()
    {
        var onTop = Window(Overlay) with { IsTopmost = true };
        var taskbar = Window(1) with { IsTopmost = true };

        // After a click on the window, which was above its overlay in the same group.
        Assert.Equal(OrderFault.BelowTarget, Stacking.FindFault([taskbar], Overlay, belongsOnTop: true));
        Assert.Equal(OrderFault.CouldSink, Stacking.FindFault([Window(Overlay), taskbar], Overlay, belongsOnTop: true));

        // Then there is nothing to do any more, and neither if Windows does not let the overlay go there.
        Assert.Equal(OrderFault.None, Stacking.FindFault([onTop, taskbar], Overlay, belongsOnTop: true));
        Assert.Equal(OrderFault.None, Stacking.FindFault([Window(Overlay), taskbar], Overlay, belongsOnTop: false));

        // Another window has come to the front.
        Assert.Equal(OrderFault.WindowBetween, Stacking.FindFault([Window(2), onTop, taskbar], Overlay, belongsOnTop: false));
        Assert.Equal(OrderFault.None, Stacking.FindFault([Window(Overlay), Window(2), taskbar], Overlay, belongsOnTop: false));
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
    public void Knows_what_lies_above_a_window()
    {
        StackedWindow[] all = [Window(1), Window(2), Window(3)];
        Assert.Equal([2, 1], Stacking.Above(all, 3).Select(window => (int)window.Handle));
        Assert.Empty(Stacking.Above(all, 1));
    }

    [Fact]
    public void Several_windows_can_hide_another_one_together()
    {
        var area = new PixelRect(0, 0, 100, 100);
        var left = new PixelRect(-10, -10, 70, 200);
        Assert.False(Stacking.IsHidden(area, []));
        Assert.False(Stacking.IsHidden(area, [left]));
        Assert.True(Stacking.IsHidden(area, [left, new PixelRect(50, 0, 80, 100)]));
        Assert.False(Stacking.IsHidden(area, [left, new PixelRect(50, 0, 80, 99)]));
        Assert.False(Stacking.IsHidden(area, [new PixelRect(10, 10, 80, 80)]));
    }
}

public class CoveringTests
{
    [Fact]
    public void Notices_that_a_menu_is_gone()
    {
        PixelRect[] menu = [new(10, 10, 50, 80)];
        Assert.True(Stacking.AreStillCovered([], menu));
        Assert.True(Stacking.AreStillCovered(menu, [new PixelRect(0, 0, 200, 200)]));
        Assert.False(Stacking.AreStillCovered(menu, []));
        Assert.False(Stacking.AreStillCovered(menu, [new PixelRect(12, 10, 50, 80)]));
    }
}

public class WindowChooserTests
{
    private static WindowFacts Program(int handle, double left = 0, double width = 500) => new(
        new StackedWindow(handle, true, new PixelRect(left, 0, width, 400)),
        IsOwn: false, IsShell: false, IsTool: false, HasCaption: true, HasOwner: false);

    private static int[] Choose(int front, params WindowFacts[] windows) =>
        [.. WindowChooser.Choose(windows, front).Select(window => (int)window)];

    [Fact]
    public void Takes_all_windows_on_all_monitors_and_begins_with_the_one_in_front() => Assert.Equal(
        [3, 1, 2], Choose(3, Program(1, -1920), Program(2, 600), Program(3, 2000)));

    [Fact]
    public void Leaves_out_the_desktop_own_windows_menus_and_helpers()
    {
        var other = Program(1);
        Assert.Empty(Choose(
            1,
            other with { IsOwn = true },
            other with { IsShell = true },
            other with { IsTool = true },
            other with { HasOwner = true, HasCaption = false }, // A menu.
            Program(1, width: 80),
            other with { Window = other.Window with { IsVisible = false } }));
        Assert.Equal([1], Choose(1, other with { HasOwner = true })); // A dialog.
        Assert.Equal([1], Choose(1, other with { HasCaption = false })); // A game that fills the screen.
    }

    [Fact]
    public void Leaves_out_what_nobody_can_see()
    {
        Assert.Equal([1], Choose(1, Program(1), Program(2)));
        Assert.Equal([1, 2], Choose(1, Program(1), Program(2, 100)));

        // A layer of another program that lets clicks through hides nothing, and is nothing to read either.
        var layer = Program(9);
        Assert.Equal([1], Choose(1, layer with { Window = layer.Window with { IsOverlay = true } }, Program(1)));
    }

    [Fact]
    public void Keeps_the_one_in_front_if_there_are_too_many()
    {
        var chosen = Choose(30, [.. Enumerable.Range(1, 30).Select(i => Program(i, i * 600))]);
        Assert.Equal(WindowChooser.MaximumWindows, chosen.Length);
        Assert.Equal(30, chosen[0]);
    }
}

public class PacingTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private static readonly UnreadContent Resting = new(new PixelRect(0, 0, 16, 16), false);
    private static readonly UnreadContent Moving = new(default, true);

    [Fact]
    public void Looks_most_often_at_the_window_in_front_while_it_changes()
    {
        TimeSpan Rest(bool isFront, double sinceChange, double sinceInput, double duration = 0) =>
            Pacing.RestAfterLook(duration * Second, isFront, sinceChange * Second, sinceInput * Second);

        Assert.True(Rest(true, 0.1, 0) < Rest(true, 9, 0));
        Assert.True(Rest(true, 9, 0) < Rest(true, 9, 9));
        Assert.True(Rest(true, 9, 9) < Rest(false, 9, 0));
        Assert.True(Rest(false, 0.1, 0) < Rest(false, 9, 0));
        Assert.Equal(Second, Rest(true, 0.1, 0, duration: 1));
    }

    [Fact]
    public void Reads_soon_what_rests_and_seldom_what_never_does()
    {
        Assert.True(Pacing.IsReadingDue(Resting, 0.1 * Second, 0.05 * Second, isFront: true));
        Assert.False(Pacing.IsReadingDue(Resting, 0.1 * Second, 0.05 * Second, isFront: false));
        Assert.False(Pacing.IsReadingDue(Resting, 0.1 * Second, Second, isFront: true)); // A slow program.
        Assert.False(Pacing.IsReadingDue(Moving, Second, 0.1 * Second, isFront: true));
        Assert.True(Pacing.IsReadingDue(Moving, 2 * Second, 0.1 * Second, isFront: true));
        Assert.False(Pacing.IsReadingDue(Moving, 2 * Second, Second, isFront: true));
        Assert.False(Pacing.IsReadingDue(default, 100 * Second, default, isFront: true));

        // Somebody waits for the window in front, so it does not take as long as the last reading.
        Assert.True(Pacing.IsReadingDue(Resting, 0.3 * Second, Second, isFront: true));
        Assert.False(Pacing.IsReadingDue(Resting, 0.6 * Second, Second, isFront: false));
    }

    [Fact]
    public void Does_not_read_while_words_move_unless_that_goes_on_for_long()
    {
        Assert.False(Pacing.IsReadingDue(Resting, 100 * Second, default, isFront: true, movingFor: 0.2 * Second));
        Assert.False(Pacing.IsReadingDue(Moving, 100 * Second, default, isFront: true, movingFor: 0.2 * Second));
        Assert.True(Pacing.IsReadingDue(Moving, 100 * Second, default, isFront: true, movingFor: 2 * Second));
        Assert.False(Pacing.IsReadingDue(default, 100 * Second, default, isFront: true, movingFor: 2 * Second));
    }

    [Theory]
    [InlineData(188, 183, 0, true)] // Directly after scrolling.
    [InlineData(188, 183, 3, false)] // It does not get better.
    [InlineData(188, 10, 0, false)] // A few words are never found.
    [InlineData(4, 4, 0, false)]
    public void Repeats_a_reading_at_a_bad_moment_a_few_times(int total, int notFound, int repeats, bool expected) =>
        Assert.Equal(expected, Pacing.ShouldRepeat(total, notFound, repeats));
}

public class ProductInfoTests
{
    [Fact]
    public void Display_name_comes_from_the_build() => Assert.Equal("BoldingText", ProductInfo.DisplayName);
}
