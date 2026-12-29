namespace BoldingText.Core.Tracking;

/// <summary>What people scroll with. Everything else that is typed or clicked is never told apart.</summary>
public enum ScrollInput
{
    WheelUp,
    WheelDown,
    WheelLeft,
    WheelRight,
    PageUp,
    PageDown,
    Up,
    Down,
    Home,
    End,
    Space,
    ScrollBar,
}

/// <summary>What a pressed key means for scrolling.</summary>
public enum KeyMeaning
{
    /// <summary>Nothing, such as Shift.</summary>
    None,

    /// <summary>It can scroll; see <see cref="ScrollInput"/>.</summary>
    Scroll,

    /// <summary>It writes or deletes something. Which key it was is not passed on.</summary>
    Typing,
}

/// <summary>Sorts keys and turns of the wheel. Keeps nothing.</summary>
public static class ScrollInputs
{
    /// <param name="virtualKey">The number Windows gives to the key.</param>
    /// <param name="input">What it scrolls, if it can scroll.</param>
    public static KeyMeaning FromKey(int virtualKey, out ScrollInput input)
    {
        // The arrows to the left and right are left out: they mostly do something else, such as winding a film.
        (var scrolls, input) = virtualKey switch
        {
            0x20 => (true, ScrollInput.Space),
            0x21 => (true, ScrollInput.PageUp),
            0x22 => (true, ScrollInput.PageDown),
            0x23 => (true, ScrollInput.End),
            0x24 => (true, ScrollInput.Home),
            0x26 => (true, ScrollInput.Up),
            0x28 => (true, ScrollInput.Down),
            _ => (false, default),
        };
        return scrolls ? KeyMeaning.Scroll
            : virtualKey is 0x08 or 0x0D or 0x2E // Backspace, Enter, Delete
                or (>= 0x30 and <= 0x5A) or (>= 0x60 and <= 0x6F) or (>= 0xBA and <= 0xE2) or 0xE7 ? KeyMeaning.Typing
            : KeyMeaning.None;
    }

    /// <param name="delta">How far the wheel was turned; positive is away from the user or to the right.</param>
    /// <param name="isSideways">Whether it is the wheel for left and right.</param>
    /// <returns>Null if it was not turned.</returns>
    public static ScrollInput? FromWheel(int delta, bool isSideways) => (Math.Sign(delta), isSideways) switch
    {
        (0, _) => null,
        (> 0, false) => ScrollInput.WheelUp,
        (_, false) => ScrollInput.WheelDown,
        (> 0, true) => ScrollInput.WheelRight,
        _ => ScrollInput.WheelLeft,
    };

    /// <summary>Whether the key only moves the cursor or writes, if there is a text cursor.</summary>
    public static bool IsForText(ScrollInput input) =>
        input is ScrollInput.Up or ScrollInput.Down or ScrollInput.Home or ScrollInput.End or ScrollInput.Space;
}
