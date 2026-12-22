using BoldingText.StartTest;

namespace BoldingText.Core.Tests;

public class LogReportTests
{
    private static readonly string[] Expected = ["one", "two"];

    private static IReadOnlyList<Annotation> Summarize(string log) =>
        LogReport.Summarize(log.ReplaceLineEndings("\n").Split('\n'), Expected);

    [Fact]
    public void Failures_come_first_then_measurements_then_what_passed()
    {
        var all = Summarize("""
              0.10 s  Windows
              1.00 s  --- one ---
              2.50 s  OK: first step.
              3.00 s  RESULT: PASSED
              3.00 s  --- two ---
              4.00 s  OK: it starts.
              4.10 s  Measured: 3 of 9 words.
              5.00 s  FAILED: Expected: a. Actual: b.
                    |    at Somewhere()
              5.10 s  App: broken
              5.50 s  RESULT: FAILED
              5.60 s  END: FAILED in two
            """);

        Assert.Equal(
            ["Start test: two: FAILED", "Start test, measured: two", "Start test: one: PASSED"],
            all.Select(annotation => annotation.Title));
        Assert.Equal(
            [AnnotationLevel.Error, AnnotationLevel.Notice, AnnotationLevel.Notice],
            all.Select(annotation => annotation.Level));
        Assert.Equal(
            "FAILED after 2.5 s.\nExpected: a. Actual: b.\n   at Somewhere()\nLast step that passed: it starts.\n"
            + "Error output of the app:\nbroken",
            all[0].Message);
        Assert.Equal("3 of 9 words.", all[1].Message);
        Assert.StartsWith("PASSED in 2.0 s, 1 steps:", all[2].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Names_a_gap() => Assert.Equal(
        "Start test: one: GAP",
        Summarize("  1.00 s  --- one ---\n  1.00 s  FAILED: GAP: no program.\n  1.10 s  RESULT: GAP\n  2.00 s  --- two ---\n  2.00 s  RESULT: PASSED")[0].Title);

    [Fact]
    public void What_could_not_be_tested_is_a_warning_and_never_passed()
    {
        var all = Summarize("""
              1.00 s  --- one ---
              2.00 s  OK: a step.
              2.10 s  NOT RUN: no language pack.
              2.20 s  RESULT: NOT RUN
              3.00 s  --- two ---
              3.10 s  NOT RUN: something else.
              3.20 s  RESULT: PASSED
            """);

        Assert.Equal(["Start test: one: NOT RUN", "Start test: two: NOT RUN"], all.Select(item => item.Title));
        Assert.All(all, item => Assert.Equal(AnnotationLevel.Warning, item.Level));
        Assert.Equal("NOT RUN: no language pack.\n1 other steps passed.", all[0].Message);
    }

    [Fact]
    public void A_failure_counts_more_than_what_was_not_run()
    {
        var item = Summarize("  1.00 s  --- one ---\n  2.00 s  NOT RUN: no language\n  3.00 s  FAILED: check\n  3.00 s  RESULT: NOT RUN")[0];
        Assert.Equal((AnnotationLevel.Error, "Start test: one: FAILED"), (item.Level, item.Title));
        Assert.Contains("NOT RUN: no language", item.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Reports_a_part_that_never_ended_and_those_that_never_ran()
    {
        var all = Summarize("  1.00 s  --- one ---\n  2.00 s  OK: a step.\n  9.00 s  half a li");

        Assert.Equal(["Start test: one: FAILED", "Start test: parts that did not run"], all.Select(item => item.Title));
        Assert.Contains("did not come to its end", all[0].Message, StringComparison.Ordinal);
        Assert.Contains("Last step that passed: a step.", all[0].Message, StringComparison.Ordinal);
        Assert.Contains("half a li", all[0].Message, StringComparison.Ordinal);
        Assert.Contains("two", all[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Reports_the_time_limit_in_the_part_that_reached_it()
    {
        var error = Summarize("  1.00 s  --- one ---\n420.00 s  FAILED: time limit\n420.00 s  END: time limit")[0];
        Assert.Contains("time limit", error.Message, StringComparison.Ordinal);
        Assert.Contains("419.0 s", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Reports_a_failure_before_the_first_part()
    {
        Assert.Contains("no window", Summarize("  1.00 s  Windows\n  2.00 s  FAILED: no window")[0].Message, StringComparison.Ordinal);
        Assert.Contains("before the first part", Summarize("  1.00 s  Windows")[0].Message, StringComparison.Ordinal);
        Assert.Contains("no log", LogReport.Summarize([], Expected)[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_failed_check_counts_even_if_the_part_went_on() =>
        Assert.Equal(AnnotationLevel.Error, Summarize("  1.00 s  --- one ---\n  2.00 s  FAILED: check\n  3.00 s  RESULT: PASSED")[0].Level);

    [Fact]
    public void Masks_special_characters() => Assert.Equal(
        "::error title=a%3A b%2C 5 %25::50 %25, a: b%0D%0Anext",
        new Annotation(AnnotationLevel.Error, "a: b, 5 %", "50 %, a: b\r\nnext").ToString());

    [Fact]
    public void Shows_when_a_message_was_shortened()
    {
        var fits = new Annotation(AnnotationLevel.Notice, "t", new string('x', Annotation.MaximumLength)).ToString();
        Assert.DoesNotContain("shortened", fits, StringComparison.Ordinal);

        var text = new Annotation(AnnotationLevel.Notice, "t", new string('x', 5000)).ToString();
        Assert.EndsWith("%0A[shortened by 1004 characters, see start-test.log]", text, StringComparison.Ordinal);
        Assert.True(text.Length <= Annotation.MaximumLength + "::notice title=t::%0A".Length);
    }

    [Fact]
    public void Spreads_long_measurements_over_several_messages()
    {
        var values = Enumerable.Range(0, 60).Select(i => $"  1.00 s  Measured: {i} {new string('x', 100)}");
        var all = Summarize($"  1.00 s  --- one ---\n{string.Join('\n', values)}\n  2.00 s  RESULT: PASSED\n  2.00 s  --- two ---\n  2.00 s  RESULT: PASSED");

        Assert.Equal(["Start test, measured: one (1 of 2)", "Start test, measured: one (2 of 2)"], all.Take(2).Select(item => item.Title));
        Assert.All(all, item => Assert.DoesNotContain("shortened", item.ToString(), StringComparison.Ordinal));
        Assert.StartsWith("0 x", all[0].Message, StringComparison.Ordinal);
        Assert.Contains("\n59 x", all[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Stays_within_ten_per_level()
    {
        var log = string.Join('\n', Enumerable.Range(0, 14).Select(i =>
            $"  1.00 s  --- p{i} ---\n  1.00 s  FAILED: f{i}\n  1.00 s  RESULT: FAILED"));
        var all = LogReport.Summarize(log.Split('\n'), []);

        Assert.Equal(LogReport.MaximumPerLevel, all.Count);
        Assert.Contains("f13", all[^1].Message, StringComparison.Ordinal);
    }
}
