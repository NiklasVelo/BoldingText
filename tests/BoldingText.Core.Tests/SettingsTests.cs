using BoldingText.Core.Settings;

namespace BoldingText.Core.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("BoldingText-tests-").FullName;

    private SettingsFile File => new(Path.Combine(_folder, "sub", "settings.json"));

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private AppSettings Load(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File.Path)!);
        System.IO.File.WriteAllText(File.Path, content);
        return File.Load();
    }

    [Fact]
    public void Returns_what_was_saved()
    {
        var settings = new AppSettings
        {
            Percent = 65,
            Weight = 900,
            Shortcut = new Shortcut(ShortcutModifiers.AltShift, "B"),
        };

        Assert.True(File.Save(AppSettings.Default));
        Assert.True(File.Save(settings));

        Assert.Equal(settings, File.Load());
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(File.Path)!));
    }

    [Fact]
    public void The_file_can_be_read_by_people()
    {
        File.Save(AppSettings.Default);
        Assert.Equal(
            "{ \"percent\": 40, \"weight\": 700, \"shortcut\": \"Ctrl+Shift+F9\", \"regionShortcut\": \"Ctrl+Shift+F10\" }",
            string.Join(' ', System.IO.File.ReadAllText(File.Path).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
    }

    [Fact]
    public void Keeps_the_shortcut_for_the_area()
    {
        var wanted = new Shortcut(ShortcutModifiers.AltShift, "R");
        File.Save(AppSettings.Default with { RegionShortcut = wanted });
        Assert.Equal(wanted, File.Load().RegionShortcut);
    }

    [Theory]
    [InlineData("F10", "Ctrl+Shift+F11")]
    [InlineData("F11", "Ctrl+Shift+F10")]
    [InlineData("F9", "Ctrl+Shift+F10")]
    public void Both_shortcuts_are_never_the_same(string key, string expected)
    {
        // As in the file of an earlier version, which knew only one.
        var settings = AppSettings.Default with { Shortcut = new Shortcut(ShortcutModifiers.CtrlShift, key) };
        Assert.Equal(expected, settings.RegionShortcut.ToString());
        Assert.NotEqual(settings.Shortcut, (settings with { RegionShortcut = settings.Shortcut }).RegionShortcut);
    }

    [Fact]
    public void A_missing_file_gives_the_defaults()
    {
        var settings = File.Load();
        Assert.Equal((40, 700, "Ctrl+Shift+F9"), (settings.Percent, settings.Weight, settings.Shortcut.ToString()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ broken")]
    [InlineData("null")]
    [InlineData("[1, 2]")]
    [InlineData("\0\0\0\0")]
    [InlineData("{\"percent\": 50, \"percent\": 60}")]
    public void A_broken_file_gives_the_defaults(string content) => Assert.Equal(AppSettings.Default, Load(content));

    [Fact]
    public void A_huge_file_is_not_read() =>
        Assert.Equal(AppSettings.Default, Load("{\"percent\": 50}" + new string(' ', 100_000)));

    [Fact]
    public void One_wrong_value_does_not_cost_the_others()
    {
        var settings = Load("{\"percent\": \"much\", \"weight\": 900, \"shortcut\": \"Ctrl+C\", \"unknown\": {}}");
        Assert.Equal(AppSettings.Default with { Weight = 900 }, settings);

        Assert.Equal(70, Load("{\"percent\": 70, \"weight\": [], \"shortcut\": 5}").Percent);
    }

    [Theory]
    [InlineData(-5, 10)]
    [InlineData(9, 10)]
    [InlineData(10, 10)]
    [InlineData(100, 100)]
    [InlineData(2147483647, 100)]
    public void The_length_stays_within_its_limits(int value, int expected) =>
        Assert.Equal(expected, Load($"{{\"percent\": {value}}}").Percent);

    [Theory]
    [InlineData(600, 600)]
    [InlineData(400, 700)]
    [InlineData(5000, 700)]
    public void Only_offered_weights_are_used(int value, int expected) =>
        Assert.Equal(expected, Load($"{{\"weight\": {value}}}").Weight);

    [Fact]
    public void A_place_that_cannot_be_written_is_no_crash()
    {
        // A folder has the name of the file.
        Directory.CreateDirectory(File.Path);
        Assert.False(File.Save(AppSettings.Default));
        Assert.Equal(AppSettings.Default, File.Load());
        Assert.False(new SettingsFile(string.Empty).Save(AppSettings.Default));
    }

    [Theory]
    [InlineData("ctrl+shift+f1", "Ctrl+Shift+F1")]
    [InlineData("Alt+Shift+z", "Alt+Shift+Z")]
    [InlineData("Ctrl+Shift+0", "Ctrl+Shift+0")]
    public void Reads_shortcuts(string text, string expected) => Assert.Equal(expected, Shortcut.Parse(text)?.ToString());

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("F9")]
    [InlineData("Ctrl+F9")]
    [InlineData("Ctrl+Shift+")]
    [InlineData("Ctrl+Shift+F12")]
    [InlineData("Ctrl+Shift+F9 ")]
    [InlineData("Ctrl+Alt+F9")]
    public void Rejects_other_shortcuts(string? text) => Assert.Null(Shortcut.Parse(text));

    [Fact]
    public void Knows_the_key_codes_of_windows()
    {
        Assert.Equal(0x78, Shortcut.Default.VirtualKey);
        Assert.Equal(0x70, Shortcut.Parse("Ctrl+Shift+F1")!.VirtualKey);
        Assert.Equal(0x41, Shortcut.Parse("Ctrl+Shift+A")!.VirtualKey);
        Assert.All(Shortcut.Keys, key => Assert.NotNull(Shortcut.Parse("Alt+Shift+" + key)));
    }
}
