using System.Windows.Threading;

namespace BoldingText.App.Automation;

/// <summary>
/// A thread for work that takes long or waits for another program. If that program hangs, only this thread waits with it;
/// the app stays usable and can start another one.
/// </summary>
internal sealed class AutomationWorker : IDisposable
{
    private readonly Dispatcher _dispatcher;

    public AutomationWorker()
    {
        // Drawing objects need a dispatcher. One of our own keeps them off the shared threads.
        var started = new TaskCompletionSource<Dispatcher>();
        new Thread(() =>
        {
            started.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = nameof(AutomationWorker),
        }.Start();
        _dispatcher = started.Task.Result;
    }

    /// <summary>Runs a request. The task is cancelled if the worker ends first.</summary>
    /// <param name="request">The request.</param>
    /// <param name="isUrgent">Whether it comes before others that are waiting.</param>
    public Task<T> RunAsync<T>(Func<T> request, bool isUrgent = true) =>
        _dispatcher.InvokeAsync(request, isUrgent ? DispatcherPriority.Normal : DispatcherPriority.Background).Task;

    /// <summary>Ends the thread after the requests that are already waiting.</summary>
    public void Dispose() => _dispatcher.BeginInvokeShutdown(DispatcherPriority.ApplicationIdle);
}
