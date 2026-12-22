using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BoldingText.Core.Settings;

/// <summary>
/// Keeps the settings in a small file in the user's profile. Neither a missing nor a broken file is an error: what
/// cannot be read has its default value.
/// </summary>
public sealed class SettingsFile(string path)
{
    /// <summary>The real file has about 100 bytes. Anything much larger is something else.</summary>
    private const long MaximumSize = 64 * 1024;

    /// <summary>Made to be read by people too. The default would write the "+" of a shortcut as a number.</summary>
    private static readonly JsonSerializerOptions Readable = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string Path { get; } = path;

    public AppSettings Load()
    {
        try
        {
            var file = new FileInfo(Path);
            if (!file.Exists || file.Length > MaximumSize || JsonNode.Parse(File.ReadAllText(Path)) is not JsonObject values)
            {
                return AppSettings.Default;
            }

            // Each value on its own, so that one mistake does not cost the others.
            var defaults = AppSettings.Default;
            return new AppSettings
            {
                Percent = Read<int>(values, "percent") ?? defaults.Percent,
                Weight = Read<int>(values, "weight") ?? defaults.Weight,
                Shortcut = Shortcut.Parse(ReadText(values, "shortcut")) ?? defaults.Shortcut,
                RegionShortcut = Shortcut.Parse(ReadText(values, "regionShortcut")) ?? defaults.RegionShortcut,
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException
            or ArgumentException or NotSupportedException or InvalidOperationException)
        {
            // ArgumentException also covers names that occur twice.
            return AppSettings.Default;
        }
    }

    /// <summary>Writes the settings. Returns false if that is not possible; they are then lost when the app ends.</summary>
    public bool Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var temporary = Path + ".tmp";
        try
        {
            if (System.IO.Path.GetDirectoryName(Path) is { Length: > 0 } folder)
            {
                Directory.CreateDirectory(folder);
            }

            // First next to it: if the computer goes off meanwhile, the old file is still complete.
            var values = new JsonObject
            {
                ["percent"] = settings.Percent,
                ["weight"] = settings.Weight,
                ["shortcut"] = settings.Shortcut.ToString(),
                ["regionShortcut"] = settings.RegionShortcut.ToString(),
            };
            File.WriteAllText(temporary, values.ToJsonString(Readable));
            File.Move(temporary, Path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private static T? Read<T>(JsonObject values, string name)
        where T : struct =>
        values[name] is JsonValue value && value.TryGetValue<T>(out var result) ? result : null;

    private static string? ReadText(JsonObject values, string name) =>
        values[name] is JsonValue value && value.TryGetValue<string>(out var result) ? result : null;
}
