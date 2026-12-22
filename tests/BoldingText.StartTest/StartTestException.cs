using System.Text;

namespace BoldingText.StartTest;

/// <summary>The app, or the desktop it runs on, did not do what the test expects.</summary>
internal sealed class StartTestException(string message) : Exception(message)
{
    /// <summary>The message, and where it happened: the topmost lines of the stack are enough for that.</summary>
    public static string Describe(Exception exception)
    {
        var text = new StringBuilder();
        for (var error = exception; error is not null && text.Length < 3000; error = error.InnerException)
        {
            text.Append(text.Length > 0 ? "\nCaused by " : string.Empty);
            text.Append(error is StartTestException ? error.Message : $"{error.GetType().FullName}: {error.Message}");
            foreach (var line in (error.StackTrace ?? string.Empty).ReplaceLineEndings("\n").Split('\n')
                .Take(error is StartTestException ? 3 : 6))
            {
                text.Append('\n').Append(line);
            }
        }

        return text.ToString();
    }
}
