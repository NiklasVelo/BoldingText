using BoldingText.Core.Geometry;
using BoldingText.Core.Tracking;

namespace BoldingText.Core.Tests;

public class ScrollGateTests
{
    private static readonly PageMotion Still = new(100, 0, 0);
    private static readonly PageMotion Scrolling = new(100, 60, 40);
    private readonly ScrollGate _gate = new();

    private static TimeSpan Ms(double value) => TimeSpan.FromMilliseconds(value);

    private void Look(PageMotion motion, int taken, int sinceInput = 0) => _gate.OnLook(motion, Ms(taken), Ms(sinceInput));

    [Theory]
    [InlineData(ScrollInput.WheelDown)]
    [InlineData(ScrollInput.WheelUp)]
    [InlineData(ScrollInput.PageDown)]
    [InlineData(ScrollInput.Down)]
    [InlineData(ScrollInput.Space)]
    [InlineData(ScrollInput.ScrollBar)]
    public void The_first_sign_hides_the_emphasis_before_anything_has_moved(ScrollInput input)
    {
        Assert.False(_gate.IsHidden);
        _gate.OnInput(input, Ms(1000));
        Assert.True(_gate.IsHidden);
    }

    [Fact]
    public void It_comes_back_soon_after_the_page_has_come_to_rest()
    {
        _gate.OnInput(ScrollInput.WheelDown, Ms(1000));
        for (var time = 1030; time <= 1300; time += 30)
        {
            Look(Scrolling, time);
            Assert.True(_gate.IsHidden);
        }

        Look(Still, 1330);
        Assert.True(_gate.IsHidden);
        Look(Still, 1300 + (int)ScrollTimes.Settle.TotalMilliseconds);
        Assert.False(_gate.IsHidden);
        Assert.Equal(1, _gate.Count);
    }

    [Fact]
    public void A_picture_from_before_the_input_shows_nothing_again()
    {
        // It was under way when the wheel was turned, and is compared only now.
        _gate.OnInput(ScrollInput.WheelDown, Ms(1000));
        Look(Still, 990);
        Look(Scrolling, 995);
        Look(Still, 1100);
        Assert.True(_gate.IsHidden);
    }

    [Fact]
    public void Turning_the_wheel_at_the_end_of_the_page_hides_it_only_for_a_moment()
    {
        var hidden = 0;
        for (var time = 1000; time < 6000; time += 20)
        {
            _gate.OnInput(ScrollInput.WheelDown, Ms(time));
            Look(Still, time + 10);
            hidden += _gate.IsHidden ? 20 : 0;
        }

        Assert.False(_gate.IsHidden);
        Assert.Equal(1, _gate.Count);
        Assert.InRange(hidden, 1, ScrollTimes.Response.TotalMilliseconds + 20);

        // The other direction can still scroll, and after that this one, too.
        _gate.OnInput(ScrollInput.WheelUp, Ms(6000));
        Assert.True(_gate.IsHidden);
        Look(Scrolling, 6030);
        Look(Still, 6200);
        Assert.False(_gate.IsHidden);
        _gate.OnInput(ScrollInput.WheelDown, Ms(7000));
        Assert.True(_gate.IsHidden);
    }

    [Fact]
    public void A_page_that_reacts_late_is_hidden_again()
    {
        _gate.OnInput(ScrollInput.WheelDown, Ms(1000));
        Look(Still, 1160);
        Assert.False(_gate.IsHidden);
        Look(Scrolling, 1400, sinceInput: 400);
        Assert.True(_gate.IsHidden);
    }

    [Fact]
    public void A_touchpad_or_a_scroll_bar_of_a_browser_is_noticed_by_the_picture()
    {
        Look(Scrolling, 1000, sinceInput: 5);
        Assert.True(_gate.IsHidden);
        Look(Still, 1100, sinceInput: 105);
        Assert.False(_gate.IsHidden);
    }

    [Theory]
    [InlineData(0, 1)] // A number that counts.
    [InlineData(0, 3)]
    [InlineData(10, 0)] // A line of news that glides past.
    [InlineData(0, 100)] // Another page: the old words are gone anyway.
    public void Small_changes_hide_nothing(int moved, int gone)
    {
        for (var time = 0; time < 3000; time += 50)
        {
            Look(new PageMotion(100, moved, gone, 0.9), time);
            Assert.False(_gate.IsHidden);
        }
    }

    [Fact]
    public void A_film_or_a_number_that_counts_does_not_keep_it_hidden()
    {
        _gate.OnInput(ScrollInput.WheelDown, Ms(1000));
        Look(new PageMotion(100, 0, 1, 0.6), 1100);
        Look(new PageMotion(100, 0, 1, 0.6), 1160);
        Assert.False(_gate.IsHidden);
    }

    [Fact]
    public void Text_that_moves_by_itself_keeps_its_emphasis()
    {
        for (var time = 5000; time < 20000; time += 50)
        {
            Look(Scrolling, time, sinceInput: time);
            Assert.False(_gate.IsHidden);
        }

        // Also if somebody has scrolled before.
        _gate.OnInput(ScrollInput.WheelDown, Ms(20000));
        for (var time = 20050; time < 23000; time += 50)
        {
            Look(Scrolling, time, sinceInput: time - 20000);
        }

        Assert.False(_gate.IsHidden);
    }

    [Fact]
    public void Writing_hides_nothing()
    {
        _gate.OnTyping(Ms(1000));
        _gate.OnInput(ScrollInput.Space, Ms(1200));
        _gate.OnInput(ScrollInput.Down, Ms(1300));
        Look(Scrolling, 1400); // A new line pushes the others down.
        Assert.False(_gate.IsHidden);
        _gate.OnInput(ScrollInput.Down, Ms(9000), hasTextCursor: true);
        Assert.False(_gate.IsHidden);

        _gate.OnInput(ScrollInput.PageDown, Ms(9000), hasTextCursor: true);
        Assert.True(_gate.IsHidden);
    }

    [Fact]
    public void A_window_that_is_minimised_or_resized_shows_only_what_was_checked_afterwards()
    {
        _gate.OnAway(Ms(1000));
        Look(Still, 990); // Taken before, compared after.
        Assert.True(_gate.IsHidden);
        Look(Still, 1400);
        Assert.False(_gate.IsHidden);

        _gate.OnResize(Ms(2000));
        Look(Still, 2030);
        Assert.True(_gate.IsHidden);
        _gate.OnResize(Ms(2060));
        Look(Still, 2100);
        Assert.True(_gate.IsHidden);
        Look(Still, 2150);
        Assert.False(_gate.IsHidden);
    }

    [Fact]
    public void In_another_tab_the_same_key_may_scroll()
    {
        _gate.OnInput(ScrollInput.PageDown, Ms(1000));
        Look(Still, 1200);
        _gate.OnInput(ScrollInput.PageDown, Ms(1300));
        Assert.False(_gate.IsHidden);
        _gate.OnOtherPage();
        _gate.OnInput(ScrollInput.PageDown, Ms(1400));
        Assert.True(_gate.IsHidden);
    }

    [Fact]
    public void A_real_page_is_hidden_while_it_glides_and_then_shows_every_word_in_its_place()
    {
        // The wheel is turned at 50 ms. The page follows from 90 ms on, far enough that some pictures have no word in common.
        double[] glide = [0, 0, 0, 40, 170, 700, 1180, 1290, 1300, 1300, 1300, 1300, 1300, 1300, 1300, 1300];
        var (tracker, first) = (new PageTracker(), ScrollingTests.View(0));
        var read = new ReadWords(ScrollingTests.Read(0), first, first.Bounds, first.Bounds);
        Assert.NotEmpty(tracker.Look(first, [], TimeSpan.Zero, read).Words);
        for (var i = 1; i < glide.Length; i++)
        {
            var time = i * 30;
            if (i == 2)
            {
                _gate.OnInput(ScrollInput.WheelDown, Ms(50));
            }

            var now = ScrollingTests.View(glide[i]);
            var result = tracker.Look(now, [], Ms(time));
            _gate.OnLook(result.Motion, Ms(time), Ms(Math.Max(0, time - 50)));
            if (i < 2)
            {
                Assert.False(_gate.IsHidden);
            }
            else if (glide[i] < 1300)
            {
                Assert.True(_gate.IsHidden, $"shown at {time} ms");
            }

            if (!_gate.IsHidden)
            {
                Assert.All(result.Words, word => Assert.True(word.Print.Matches(now, word.X, word.Y)));
            }
        }

        Assert.False(_gate.IsHidden);
        Assert.Equal(1, _gate.Count);
    }

    [Theory]
    [InlineData(0x22, KeyMeaning.Scroll, ScrollInput.PageDown)]
    [InlineData(0x20, KeyMeaning.Scroll, ScrollInput.Space)]
    [InlineData(0x26, KeyMeaning.Scroll, ScrollInput.Up)]
    [InlineData(0x41, KeyMeaning.Typing, default(ScrollInput))] // A
    [InlineData(0x0D, KeyMeaning.Typing, default(ScrollInput))] // Enter
    [InlineData(0x10, KeyMeaning.None, default(ScrollInput))] // Shift
    [InlineData(0x25, KeyMeaning.None, default(ScrollInput))] // Arrow to the left
    public void Tells_keys_that_scroll_from_letters(int key, KeyMeaning meaning, ScrollInput expected)
    {
        Assert.Equal(meaning, ScrollInputs.FromKey(key, out var input));
        Assert.Equal(expected, input);
    }

    [Fact]
    public void Tells_the_directions_of_the_wheel()
    {
        Assert.Equal(ScrollInput.WheelDown, ScrollInputs.FromWheel(-120, false));
        Assert.Equal(ScrollInput.WheelUp, ScrollInputs.FromWheel(3, false)); // A touchpad takes small steps.
        Assert.Equal(ScrollInput.WheelRight, ScrollInputs.FromWheel(120, true));
        Assert.Null(ScrollInputs.FromWheel(0, false));
    }

    [Fact]
    public void The_wheel_reaches_only_the_window_below_the_pointer()
    {
        StackedWindow[] windows =
        [
            new(1, true, new PixelRect(0, 0, 1000, 1000), IsOverlay: true),
            new(2, true, new PixelRect(0, 0, 100, 100)),
            new(3, true, new PixelRect(50, 0, 200, 100)),
        ];
        Assert.Equal(2, Stacking.FindAt(windows, 60, 50));
        Assert.Equal(3, Stacking.FindAt(windows, 100, 50));
        Assert.Equal(0, Stacking.FindAt(windows, 500, 500));
    }
}
