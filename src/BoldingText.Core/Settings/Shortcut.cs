namespace BoldingText.Core.Settings;

public enum ShortcutModifiers
{
    CtrlShift,
    AltShift,
}

/// <summary>
/// A system-wide keyboard shortcut. Always two modifiers and one key: with a single modifier, it would take shortcuts
/// such as Ctrl+C away from all other programs. Ctrl+Alt is not offered, because it equals AltGr on many keyboards.
/// </summary>
/// <param name="Modifiers">The keys held down.</param>
/// <param name="Key">One of <see cref="Keys"/>.</param>
public sealed record Shortcut(ShortcutModifiers Modifiers, string Key)
{
    public static Shortcut Default { get; } = new(ShortcutModifiers.CtrlShift, "F9");

    /// <summary>For choosing an area: the usual one, and one in case that is taken by the other shortcut.</summary>
    public static IReadOnlyList<Shortcut> RegionDefaults { get; } =
        [new(ShortcutModifiers.CtrlShift, "F10"), new(ShortcutModifiers.CtrlShift, "F11")];

    /// <summary>All keys that can be chosen. F12 is missing because Windows reserves it for debuggers.</summary>
    public static IReadOnlyList<string> Keys { get; } =
    [
        .. Enumerable.Range(1, 11).Select(number => $"F{number}"),
        .. Enumerable.Range('A', 26).Select(letter => ((char)letter).ToString()),
        .. Enumerable.Range('0', 10).Select(digit => ((char)digit).ToString()),
    ];

    /// <summary>The virtual key code of Windows.</summary>
    public int VirtualKey => Key.Length == 1 ? Key[0] : 0x6F + int.Parse(Key.AsSpan(1), provider: null);

    public static string Describe(ShortcutModifiers modifiers) =>
        modifiers == ShortcutModifiers.AltShift ? "Alt+Shift" : "Ctrl+Shift";

    /// <summary>Reads what <see cref="ToString"/> writes; null if it is anything else.</summary>
    public static Shortcut? Parse(string? text)
    {
        foreach (var modifiers in Enum.GetValues<ShortcutModifiers>())
        {
            var start = Describe(modifiers) + "+";
            if (text?.StartsWith(start, StringComparison.OrdinalIgnoreCase) == true
                && Keys.FirstOrDefault(key => text.AsSpan(start.Length).Equals(key, StringComparison.OrdinalIgnoreCase)) is { } key)
            {
                return new Shortcut(modifiers, key);
            }
        }

        return null;
    }

    public override string ToString() => $"{Describe(Modifiers)}+{Key}";
}
