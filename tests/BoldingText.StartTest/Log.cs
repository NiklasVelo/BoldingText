using System.Diagnostics;
using System.IO;

namespace BoldingText.StartTest;

/// <summary>Writes to the console and to a file at once. Never contains text read from the screen.</summary>
internal sealed class Log(string path)
{
    private readonly Lock _lock = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public void Write(string message)
    {
        var line = FormattableString.Invariant($"{_clock.Elapsed.TotalSeconds,6:0.00} s  {message}");
        lock (_lock)
        {
            Console.WriteLine(line);
            File.AppendAllText(path, line + Environment.NewLine);
        }
    }
}
