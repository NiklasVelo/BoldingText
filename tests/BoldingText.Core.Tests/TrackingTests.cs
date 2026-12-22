using BoldingText.Core.Capture;
using BoldingText.Core.Geometry;
using BoldingText.Core.Tracking;

namespace BoldingText.Core.Tests;

public class ChangeDetectorTests
{
    private static readonly TargetState Before = State(0, 0);

    private static TargetState State(
        double x, double y, double width = 300, string? text = "text", double scrolled = 0) =>
        new(new PixelRect(x, y, width, 200), text is null ? null : new VisibleText(text, new PixelRect(x + 5, y + 5 - scrolled, 80, 20)));

    [Fact]
    public void Same_state_is_no_change() => Assert.Equal(TargetChange.None, ChangeDetector.Compare(Before, State(0, 0)));

    [Fact]
    public void Rounding_noise_is_no_change() =>
        Assert.Equal(TargetChange.None, ChangeDetector.Compare(Before, State(0.3, -0.3)));

    [Fact]
    public void Another_position_is_a_move() =>
        Assert.Equal(TargetChange.Moved, ChangeDetector.Compare(Before, State(-40, 25)));

    [Fact]
    public void Another_size_invalidates() =>
        Assert.Equal(TargetChange.Invalidated, ChangeDetector.Compare(Before, State(0, 0, width: 310)));

    [Fact]
    public void Another_text_invalidates() =>
        Assert.Equal(TargetChange.Invalidated, ChangeDetector.Compare(Before, State(0, 0, text: "Text")));

    [Fact]
    public void Scrolling_invalidates() =>
        Assert.Equal(TargetChange.Invalidated, ChangeDetector.Compare(Before, State(0, 0, scrolled: 3)));

    [Fact]
    public void Scrolling_while_moving_invalidates() =>
        Assert.Equal(TargetChange.Invalidated, ChangeDetector.Compare(Before, State(50, 50, scrolled: 3)));

    [Fact]
    public void Vanished_text_invalidates() =>
        Assert.Equal(TargetChange.Invalidated, ChangeDetector.Compare(Before, State(0, 0, text: null)));
}

public class RefreshSchedulerTests
{
    private static readonly TimeSpan Quiet = Ms(50);
    private readonly RefreshScheduler _scheduler = new(Quiet);

    private static TimeSpan Ms(int value) => TimeSpan.FromMilliseconds(value);

    /// <summary>Enables and completes the first capture at time 0.</summary>
    private void Show()
    {
        _scheduler.Enable(Ms(0));
        Assert.True(_scheduler.TryBegin(Ms(0), out var ticket));
        Assert.True(_scheduler.Complete(ticket, succeeded: true, retry: false, Ms(0)));
    }

    [Fact]
    public void Does_nothing_while_disabled()
    {
        _scheduler.Notify(TargetChange.Invalidated, Ms(0));
        Assert.False(_scheduler.TryBegin(Ms(1000), out _));
        Assert.False(_scheduler.IsContentValid);
    }

    [Fact]
    public void Captures_at_once_when_enabled_and_then_rests()
    {
        Show();
        Assert.True(_scheduler.IsContentValid);
        Assert.False(_scheduler.TryBegin(Ms(1000), out _));
    }

    [Fact]
    public void Hides_on_scroll_and_waits_until_it_is_quiet()
    {
        Show();
        _scheduler.Notify(TargetChange.Invalidated, Ms(100));
        Assert.False(_scheduler.IsContentValid);

        _scheduler.Notify(TargetChange.Invalidated, Ms(140));
        Assert.False(_scheduler.TryBegin(Ms(160), out _));
        Assert.True(_scheduler.TryBegin(Ms(190), out _));
    }

    [Fact]
    public void Stays_visible_while_moving_but_captures_again()
    {
        Show();
        _scheduler.Notify(TargetChange.Moved, Ms(100));
        Assert.True(_scheduler.IsContentValid);
        Assert.True(_scheduler.TryBegin(Ms(150), out _));
    }

    [Fact]
    public void No_change_does_not_cause_a_capture()
    {
        Show();
        _scheduler.Notify(TargetChange.None, Ms(100));
        Assert.True(_scheduler.IsContentValid);
        Assert.False(_scheduler.TryBegin(Ms(1000), out _));
    }

    [Fact]
    public void Runs_only_one_capture_at_a_time()
    {
        _scheduler.Enable(Ms(0));
        Assert.True(_scheduler.TryBegin(Ms(0), out var ticket));
        _scheduler.Notify(TargetChange.Invalidated, Ms(10));
        Assert.False(_scheduler.TryBegin(Ms(500), out _));

        Assert.False(_scheduler.Complete(ticket, succeeded: true, retry: false, Ms(500)));
        Assert.True(_scheduler.TryBegin(Ms(500), out _));
    }

    [Fact]
    public void Drops_a_result_that_is_out_of_date()
    {
        Show();
        _scheduler.Notify(TargetChange.Invalidated, Ms(100));
        Assert.True(_scheduler.TryBegin(Ms(150), out var ticket));
        _scheduler.Notify(TargetChange.Moved, Ms(160));

        Assert.False(_scheduler.Complete(ticket, succeeded: true, retry: false, Ms(170)));
        Assert.False(_scheduler.IsContentValid);
    }

    [Fact]
    public void Drops_a_result_after_switching_off_and_on_again()
    {
        _scheduler.Enable(Ms(0));
        Assert.True(_scheduler.TryBegin(Ms(0), out var old));
        _scheduler.Disable();
        _scheduler.Enable(Ms(10));

        Assert.False(_scheduler.Complete(old, succeeded: true, retry: false, Ms(20)));
        Assert.True(_scheduler.TryBegin(Ms(20), out var current));
        Assert.True(_scheduler.Complete(current, succeeded: true, retry: false, Ms(30)));
    }

    [Fact]
    public void Switching_off_hides_at_once()
    {
        Show();
        _scheduler.Disable();
        Assert.False(_scheduler.IsContentValid);
        Assert.False(_scheduler.TryBegin(Ms(1000), out _));
    }

    [Fact]
    public void Tries_again_only_when_asked_to()
    {
        _scheduler.Enable(Ms(0));
        Assert.True(_scheduler.TryBegin(Ms(0), out var first));
        Assert.False(_scheduler.Complete(first, succeeded: false, retry: true, Ms(10)));
        Assert.False(_scheduler.TryBegin(Ms(20), out _));

        Assert.True(_scheduler.TryBegin(Ms(60), out var second));
        Assert.False(_scheduler.Complete(second, succeeded: false, retry: false, Ms(70)));
        Assert.False(_scheduler.TryBegin(Ms(1000), out _));
    }

    [Fact]
    public void Waits_longer_while_somebody_types_but_not_for_ever()
    {
        Show();
        _scheduler.Notify(TargetChange.Invalidated, Ms(1000), Ms(300));
        Assert.False(_scheduler.IsContentValid);
        Assert.False(_scheduler.TryBegin(Ms(1200), out _));

        _scheduler.Postpone(Ms(1200), Ms(300));
        Assert.False(_scheduler.TryBegin(Ms(1450), out _));
        Assert.True(_scheduler.TryBegin(Ms(1500), out var ticket));
        Assert.True(_scheduler.Complete(ticket, succeeded: true, retry: false, Ms(1600)));

        _scheduler.Notify(TargetChange.Invalidated, Ms(2000), Ms(300));
        for (var now = 2100; now < 5000; now += 100)
        {
            _scheduler.Postpone(Ms(now), Ms(300));
        }

        Assert.False(_scheduler.TryBegin(Ms(3499), out _));
        Assert.True(_scheduler.TryBegin(Ms(3500), out _));
    }

    [Fact]
    public void Postponing_changes_nothing_while_the_content_is_shown()
    {
        Show();
        _scheduler.Postpone(Ms(100), Ms(300));
        Assert.True(_scheduler.IsContentValid);
        Assert.False(_scheduler.TryBegin(Ms(1000), out _));
    }

    [Fact]
    public void Ignores_an_unknown_ticket()
    {
        Show();
        Assert.False(_scheduler.Complete(12345, succeeded: false, retry: true, Ms(10)));
        Assert.True(_scheduler.IsContentValid);
    }
}

public class ProductInfoTests
{
    [Fact]
    public void Display_name_comes_from_the_build() => Assert.Equal("BoldingText", ProductInfo.DisplayName);
}

public class AttentionTests
{
    [Fact]
    public void Is_calm_only_without_input_and_without_changes()
    {
        var second = TimeSpan.FromSeconds(1);
        var attention = new Attention(second);
        attention.Notice(5 * second);

        Assert.False(attention.IsCalm(5.5 * second, sinceInput: 60 * second));
        Assert.True(attention.IsCalm(6 * second, sinceInput: 60 * second));
        Assert.False(attention.IsCalm(60 * second, sinceInput: 0.2 * second));
    }
}
