using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace BoldingText.StartTest;

internal enum AnnotationLevel
{
    Error,
    Warning,
    Notice,
}

/// <summary>A message that GitHub shows on the page of a workflow run, readable for everyone.</summary>
internal sealed record Annotation(AnnotationLevel Level, string Title, string Message)
{
    /// <summary>GitHub cuts off longer messages without a hint.</summary>
    public const int MaximumLength = 4096;

    /// <summary>The workflow command that creates the annotation, in one line.</summary>
    public override string ToString()
    {
        var title = Escape(Title).Replace(":", "%3A", StringComparison.Ordinal).Replace(",", "%2C", StringComparison.Ordinal);
        return $"::{Level.ToString().ToLowerInvariant()} title={title}::{Escape(Shorten(Message))}";
    }

    private static string Shorten(string message)
    {
        if (message.Length <= MaximumLength)
        {
            return message;
        }

        const int reserve = 100;
        var end = MaximumLength - reserve;
        if (char.IsHighSurrogate(message[end - 1]))
        {
            end--;
        }

        return FormattableString.Invariant(
            $"{message[..end]}\n[shortened by {message.Length - end} characters, see start-test.log]");
    }

    private static string Escape(string text) => text
        .Replace("%", "%25", StringComparison.Ordinal)
        .Replace("\r", "%0D", StringComparison.Ordinal)
        .Replace("\n", "%0A", StringComparison.Ordinal);
}

/// <summary>
/// Sums up the log of a start test. It works on the log alone, so that it also tells what happened if the test program
/// crashed, hung or was ended.
/// </summary>
internal static partial class LogReport
{
    /// <summary>Starts a line that continues the entry above it.</summary>
    public const string Continuation = "        | ";

    public const string Passed = "PASSED";
    public const string Failed = "FAILED";
    public const string Gap = "GAP";

    /// <summary>
    /// The computer lacks something the app can do without, such as a language pack. The part has neither passed nor
    /// failed.
    /// </summary>
    public const string NotRun = "NOT RUN";

    /// <summary>GitHub shows no more per level and step.</summary>
    public const int MaximumPerLevel = 10;

    private const string FailedPrefix = Failed + ": ";
    private const string NotRunPrefix = NotRun + ": ";
    private const string MeasuredPrefix = "Measured: ";
    private const string OkPrefix = "OK: ";
    private const string AppPrefix = "App: ";
    private const string EndPrefix = "END: ";
    private const string BeforeFirst = "start";

    public static string Header(string part) => $"--- {part} ---";

    public static string Result(string result) => "RESULT: " + result;

    public static string End(string result) => EndPrefix + result;

    /// <param name="log">The lines of the log; empty if there is none.</param>
    /// <param name="expected">The parts in their order. Those missing from the log are reported too.</param>
    /// <returns>Failures first, then what could not be tested, then measurements, then what passed.</returns>
    public static IReadOnlyList<Annotation> Summarize(IEnumerable<string> log, IReadOnlyList<string> expected)
    {
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(expected);
        var parts = Parse(log);
        if (parts.Count == 0)
        {
            return [new Annotation(AnnotationLevel.Error, "Start test", "The start test wrote no log. It ended before its first step.")];
        }

        var finished = parts.Exists(part => part.Entries.Exists(entry => entry.Text.StartsWith(EndPrefix, StringComparison.Ordinal)));
        var results = new List<Annotation>();
        var measured = new List<Annotation>();
        foreach (var part in parts)
        {
            if (part.Name != BeforeFirst || part.HasFailed || parts.Count == 1)
            {
                results.Add(DescribeResult(part, finished));
            }

            var values = part.TextsOf(MeasuredPrefix);
            if (values.Count > 0)
            {
                var pages = Paginate(string.Join('\n', values).Split('\n'));
                measured.AddRange(pages.Select((page, i) => new Annotation(
                    AnnotationLevel.Notice,
                    $"Start test, measured: {part.Name}" + (pages.Count > 1 ? $" ({i + 1} of {pages.Count})" : string.Empty),
                    page)));
            }
        }

        var missing = expected.Where(name => !parts.Exists(part => part.Name == name)).ToList();
        if (missing.Count > 0)
        {
            results.Add(new Annotation(
                AnnotationLevel.Error,
                "Start test: parts that did not run",
                $"Not run: {string.Join(", ", missing)}. The test ended before."));
        }

        return
        [
            .. Limit(results.Where(annotation => annotation.Level == AnnotationLevel.Error)),
            .. Limit(results.Where(annotation => annotation.Level == AnnotationLevel.Warning)),
            .. Limit([.. measured, .. results.Where(annotation => annotation.Level == AnnotationLevel.Notice)]),
        ];
    }

    /// <summary>Spreads lines over as many messages as they need, instead of cutting off the end.</summary>
    private static List<string> Paginate(IEnumerable<string> lines)
    {
        var pages = new List<string>();
        foreach (var line in lines)
        {
            if (pages.Count > 0 && pages[^1].Length + 1 + line.Length <= Annotation.MaximumLength)
            {
                pages[^1] += "\n" + line;
            }
            else
            {
                pages.Add(line);
            }
        }

        return pages;
    }

    private static Annotation DescribeResult(Part part, bool finished)
    {
        var time = FormattableString.Invariant($"{part.Duration:0.0} s");
        var steps = part.TextsOf(OkPrefix);
        var notRun = part.TextsOf(NotRunPrefix);
        if (!part.HasFailed && (part.Result == NotRun || (part.Result == Passed && notRun.Count > 0)))
        {
            // Never as passed, even if the rest of the part was.
            return new Annotation(
                AnnotationLevel.Warning,
                $"Start test: {part.Name}: {NotRun}",
                $"{NotRun}: {(notRun.Count > 0 ? string.Join('\n', notRun) : "no reason given")}\n{steps.Count} other steps passed.");
        }

        if (part.Result == Passed && !part.HasFailed)
        {
            return new Annotation(
                AnnotationLevel.Notice,
                $"Start test: {part.Name}: {Passed}",
                $"{Passed} in {time}, {steps.Count} steps:\n{string.Join('\n', steps)}");
        }

        var text = new StringBuilder();
        var result = part.Result == Gap ? Gap : Failed;
        text.Append(CultureInfo.InvariantCulture, $"{result} after {time}.");
        if (part.Name != BeforeFirst && part.Result is null)
        {
            text.Append(" The part did not come to its end; the test program was ended or crashed.");
        }
        else if (part.Name == BeforeFirst && !part.HasFailed && !finished)
        {
            text.Append(" The test program was ended or crashed before the first part.");
        }

        foreach (var failure in part.TextsOf(FailedPrefix))
        {
            text.Append('\n').Append(failure);
        }

        foreach (var reason in notRun)
        {
            text.Append('\n').Append(NotRunPrefix).Append(reason);
        }

        text.Append("\nLast step that passed: ").Append(steps.Count > 0 ? steps[^1] : "none");

        // The end of the app's error output and other remarks help to find the cause.
        var remarks = part.Entries
            .Skip(1)
            .Select(entry => entry.Text)
            .Where(entry => !IsKnown(entry))
            .ToList();
        AppendLast(text, "\nRemarks:", remarks, 8);
        AppendLast(text, "\nError output of the app:", part.TextsOf(AppPrefix), 15);
        return new Annotation(AnnotationLevel.Error, $"Start test: {part.Name}: {result}", text.ToString());
    }

    private static bool IsKnown(string text) =>
        new[] { FailedPrefix, NotRunPrefix, MeasuredPrefix, OkPrefix, AppPrefix, "RESULT: ", EndPrefix }
            .Any(prefix => text.StartsWith(prefix, StringComparison.Ordinal));

    private static void AppendLast(StringBuilder text, string title, List<string> entries, int count)
    {
        if (entries.Count > 0)
        {
            text.Append(title);
            foreach (var entry in entries.Skip(entries.Count - count))
            {
                text.Append('\n').Append(entry);
            }
        }
    }

    /// <summary>Puts everything beyond the limit into the last annotation, so that nothing disappears.</summary>
    private static List<Annotation> Limit(IEnumerable<Annotation> annotations)
    {
        var all = annotations.ToList();
        if (all.Count <= MaximumPerLevel)
        {
            return all;
        }

        var rest = all.Skip(MaximumPerLevel - 1).ToList();
        return
        [
            .. all.Take(MaximumPerLevel - 1),
            new Annotation(
                rest[0].Level,
                $"Start test: {rest.Count} more",
                string.Join("\n\n", rest.Select(annotation => $"{annotation.Title}\n{annotation.Message}"))),
        ];
    }

    private static List<Part> Parse(IEnumerable<string> log)
    {
        var parts = new List<Part>();
        foreach (var line in log)
        {
            var match = LinePattern().Match(line);
            if (match.Success)
            {
                var entry = new Entry(
                    double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), match.Groups[2].Value);
                var header = HeaderPattern().Match(entry.Text);
                if (header.Success)
                {
                    parts.Add(new Part(header.Groups[1].Value));
                }
                else if (parts.Count == 0)
                {
                    parts.Add(new Part(BeforeFirst));
                }

                parts[^1].Entries.Add(entry);
            }
            else if (parts.Count > 0 && line.StartsWith(Continuation, StringComparison.Ordinal))
            {
                var entries = parts[^1].Entries;
                entries[^1] = entries[^1] with { Text = entries[^1].Text + "\n" + line[Continuation.Length..] };
            }
        }

        return parts;
    }

    [GeneratedRegex(@"^\s*(\d+\.\d\d) s  (.*)$")]
    private static partial Regex LinePattern();

    [GeneratedRegex("^--- (.+) ---$")]
    private static partial Regex HeaderPattern();

    private sealed record Entry(double Time, string Text);

    private sealed class Part(string name)
    {
        public string Name { get; } = name;

        public List<Entry> Entries { get; } = [];

        /// <summary>Null if the part did not come to its end.</summary>
        public string? Result => TextsOf("RESULT: ").LastOrDefault();

        /// <summary>Up to the result if there is one; the end of the whole test does not count.</summary>
        public double Duration =>
            (Entries.FindLast(entry => entry.Text.StartsWith("RESULT: ", StringComparison.Ordinal)) ?? Entries[^1]).Time
            - Entries[0].Time;

        public bool HasFailed => TextsOf(FailedPrefix).Count > 0;

        public List<string> TextsOf(string prefix) =>
        [
            .. Entries
                .Where(entry => entry.Text.StartsWith(prefix, StringComparison.Ordinal))
                .Select(entry => entry.Text[prefix.Length..]),
        ];
    }
}
