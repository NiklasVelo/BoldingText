using System.Diagnostics;
using System.IO;

namespace BoldingText.StartTest;

/// <summary>
/// Writes to the console and to a file at once. Never contains text read from the screen. The log is public, so the
/// password of the test page and personal folder names are replaced should they ever turn up in an error message.
/// </summary>
internal sealed class Log(string path)
{
    private readonly Lock _lock = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private readonly (string Text, string Replacement)[] _private =
    [
        .. new[]
        {
            (TestPage.Secret, "[password]"),
            (Path.TrimEndingDirectorySeparator(Path.GetTempPath()), "[temp]"),
            (Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "[user]"),
        }.Where(entry => entry.Item1.Length > 0),
    ];

    /// <summary>The time as it stands in front of each line.</summary>
    public TimeSpan Elapsed => _clock.Elapsed;

    public void Write(string message)
    {
        foreach (var (text, replacement) in _private)
        {
            message = message.Replace(text, replacement, StringComparison.OrdinalIgnoreCase);
        }

        message = message.TrimEnd().ReplaceLineEndings(Environment.NewLine + LogReport.Continuation);
        var line = FormattableString.Invariant($"{_clock.Elapsed.TotalSeconds,6:0.00} s  {message}");
        lock (_lock)
        {
            Console.WriteLine(line);
            File.AppendAllText(path, line + Environment.NewLine);
        }
    }
}
