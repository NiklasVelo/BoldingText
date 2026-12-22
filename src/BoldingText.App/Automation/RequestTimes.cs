using System.Diagnostics;

namespace BoldingText.App.Automation;

/// <summary>
/// Measures how long another program takes to answer, by kind of request. Also tells which request is still waiting, so
/// that a program that hangs can be told from one that is slow. Can be read from any thread.
/// </summary>
internal sealed class RequestTimes
{
    private readonly Lock _lock = new();
    private readonly List<(string Name, int Count, TimeSpan Total, TimeSpan Longest)> _finished = [];
    private string? _current;
    private long _started;

    public T Measure<T>(string name, Func<T> request)
    {
        lock (_lock)
        {
            (_current, _started) = (name, Stopwatch.GetTimestamp());
        }

        try
        {
            return request();
        }
        finally
        {
            lock (_lock)
            {
                var time = Stopwatch.GetElapsedTime(_started);
                _current = null;
                var index = _finished.FindIndex(entry => entry.Name == name);
                if (index < 0)
                {
                    _finished.Add((name, 1, time, time));
                }
                else
                {
                    var (_, count, total, longest) = _finished[index];
                    _finished[index] = (name, count + 1, total + time, time > longest ? time : longest);
                }
            }
        }
    }

    /// <summary>One line per kind of request.</summary>
    public IReadOnlyList<string> Describe()
    {
        lock (_lock)
        {
            var lines = _finished.Select(entry => FormattableString.Invariant(
                $"{entry.Name}: {entry.Total.TotalMilliseconds:0} ms, {entry.Count} requests, longest {entry.Longest.TotalMilliseconds:0} ms")).ToList();
            if (_current is not null)
            {
                lines.Add(FormattableString.Invariant(
                    $"{_current}: still waiting after {Stopwatch.GetElapsedTime(_started).TotalMilliseconds:0} ms"));
            }

            return lines;
        }
    }
}
