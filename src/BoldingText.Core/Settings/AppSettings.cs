using BoldingText.Core.Formatting;

namespace BoldingText.Core.Settings;

/// <summary>What the user can change. Every value is valid at any time.</summary>
public sealed record AppSettings
{
    public const int DefaultWeight = 700;

    public static AppSettings Default { get; } = new();

    /// <summary>The weights that can be chosen, as in OpenType: semi-bold, bold and black.</summary>
    public static IReadOnlyList<int> Weights { get; } = [600, DefaultWeight, 900];

    /// <summary>Emphasised share of each word; clamped to the limits of <see cref="EmphasisOptions"/>.</summary>
    public int Percent
    {
        get;
        init => field = Math.Clamp(value, EmphasisOptions.MinimumPercent, EmphasisOptions.MaximumPercent);
    } = EmphasisOptions.DefaultPercent;

    /// <summary>One of <see cref="Weights"/>; anything else becomes the default.</summary>
    public int Weight
    {
        get;
        init => field = Weights.Contains(value) ? value : DefaultWeight;
    } = DefaultWeight;

    /// <summary>Switches the emphasis on and off.</summary>
    public Shortcut Shortcut { get; init; } = Shortcut.Default;

    /// <summary>
    /// Chooses an area of the screen and lifts it again. Windows gives a shortcut away only once, so if both are the same,
    /// <see cref="Shortcut"/> keeps it and this one becomes another.
    /// </summary>
    public Shortcut RegionShortcut
    {
        get => field != Shortcut ? field : Shortcut.RegionDefaults.First(other => other != Shortcut);
        init;
    } = Shortcut.RegionDefaults[0];

    public EmphasisOptions Emphasis => new() { Percent = Percent };
}
