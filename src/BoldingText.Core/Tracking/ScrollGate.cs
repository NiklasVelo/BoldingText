namespace BoldingText.Core.Tracking;

/// <summary>
/// Decides when the emphasis of a window is hidden because the window is being scrolled. It is hidden with the first sign,
/// before anything has moved, and shown again only with a picture that was taken after the page has come to rest. Then all
/// words have just been checked in that picture.
/// </summary>
/// <remarks>
/// For one window and one thread. Works with times that are handed in, so that every order of events can be tested. Of the
/// keyboard it knows only when something was typed last, not what.
/// </remarks>
public sealed class ScrollGate
{
    /// <summary>What has been used since anything moved.</summary>
    private readonly HashSet<ScrollInput> _tried = [];

    /// <summary>
    /// What has moved nothing the last time, as at the end of a page or in a text field. It does not hide anything until the
    /// page is seen moving again; otherwise the emphasis would blink with every further turn.
    /// </summary>
    private readonly HashSet<ScrollInput> _useless = [];

    /// <summary>When the first input came to which the page has not reacted yet.</summary>
    private TimeSpan? _unanswered;
    private TimeSpan _lastMotion = TimeSpan.MinValue / 2;
    private TimeSpan _lastTyping = TimeSpan.MinValue / 2;

    /// <summary>Pictures up to this moment do not count.</summary>
    private TimeSpan _notBefore = TimeSpan.MinValue / 2;

    /// <summary>Whether no emphasis may be seen now.</summary>
    public bool IsHidden { get; private set; }

    /// <summary>How often it was hidden.</summary>
    public int Count { get; private set; }

    /// <summary>Somebody turns the wheel above the window, or presses a key in it.</summary>
    /// <param name="input">With what.</param>
    /// <param name="now">The time.</param>
    /// <param name="hasTextCursor">Whether the program shows a text cursor, as far as Windows knows.</param>
    public void OnInput(ScrollInput input, TimeSpan now, bool hasTextCursor = false)
    {
        if ((ScrollInputs.IsForText(input) && (hasTextCursor || now - _lastTyping < ScrollTimes.Typing))
            || _useless.Contains(input))
        {
            return;
        }

        // The first one counts: turning on and on at the end of the page must not keep it hidden.
        _unanswered ??= now;
        _tried.Add(input);
        Hide();
    }

    /// <summary>Something was typed into the window.</summary>
    public void OnTyping(TimeSpan now) => _lastTyping = now;

    /// <summary>The window has another size, and its lines may break elsewhere.</summary>
    public void OnResize(TimeSpan now)
    {
        _notBefore = now + ScrollTimes.Settle;
        Hide();
    }

    /// <summary>The window cannot be seen, as while it is minimised. Pictures from before do not count any more.</summary>
    public void OnAway(TimeSpan now)
    {
        _notBefore = now;
        Hide();
    }

    /// <summary>The window shows something else, such as another tab: what was useless there may scroll here.</summary>
    public void OnOtherPage() => _useless.Clear();

    /// <summary>The window was looked at. Only this can show the emphasis again.</summary>
    /// <param name="motion">What has moved since the last picture.</param>
    /// <param name="taken">When the picture was taken; not when the comparison was done.</param>
    /// <param name="sinceInput">Time since the last input anywhere on the computer.</param>
    public void OnLook(PageMotion motion, TimeSpan taken, TimeSpan sinceInput)
    {
        // Without an input that is known, as from a touchpad or a scroll bar, the page itself has to tell.
        var isMoving = IsHidden
            ? motion.IsNoticeable
            : motion.IsScrolling && taken - _lastTyping >= ScrollTimes.Typing;
        if (isMoving && sinceInput < ScrollTimes.Attended)
        {
            _lastMotion = taken;
            if (_unanswered < taken)
            {
                _unanswered = null;
                _tried.Clear();
            }

            if (motion.IsMostlyNew)
            {
                _useless.Clear();
            }

            Hide();
            return;
        }

        if (!IsHidden || taken <= _notBefore)
        {
            return;
        }

        if (_unanswered is { } since)
        {
            if (taken < since + ScrollTimes.Response)
            {
                return;
            }

            _useless.UnionWith(_tried);
        }
        else if (taken < _lastMotion + ScrollTimes.Settle)
        {
            return;
        }

        _unanswered = null;
        _tried.Clear();
        IsHidden = false;
    }

    private void Hide()
    {
        Count += IsHidden ? 0 : 1;
        IsHidden = true;
    }
}
