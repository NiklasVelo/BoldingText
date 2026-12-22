namespace BoldingText.StartTest;

/// <summary>The app, or the desktop it runs on, did not do what the test expects.</summary>
internal sealed class StartTestException(string message) : Exception(message);
