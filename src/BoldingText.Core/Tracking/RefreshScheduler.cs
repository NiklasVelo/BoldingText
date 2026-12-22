namespace BoldingText.Core.Tracking;

/// <summary>
/// Decides when to capture and whether the last capture may still be shown. It has no clock and no threads of its
/// own: the caller passes the time in and makes all calls from one thread.
/// </summary>
/// <remarks>
/// The rule behind it: rather show the original for a moment than emphasised words in the wrong place.
/// </remarks>
public sealed class RefreshScheduler(TimeSpan quietPeriod)
{
    private TimeSpan? _dueAt;
    private long _version;
    private long? _running;

    /// <summary>Changes are collected until nothing has happened for this long.</summary>
    public TimeSpan QuietPeriod { get; } = quietPeriod;

    public bool IsEnabled { get; private set; }

    /// <summary>Whether the overlay may show the last accepted capture.</summary>
    public bool IsContentValid { get; private set; }

    public void Enable(TimeSpan now)
    {
        if (!IsEnabled)
        {
            IsEnabled = true;
            _version++;
            _dueAt = now;
        }
    }

    public void Disable()
    {
        IsEnabled = false;
        IsContentValid = false;
        _version++;
        _dueAt = null;
    }

    public void Notify(TargetChange change, TimeSpan now)
    {
        if (!IsEnabled || change == TargetChange.None)
        {
            return;
        }

        if (change == TargetChange.Invalidated)
        {
            IsContentValid = false;
        }

        _version++;
        _dueAt = now + QuietPeriod;
    }

    /// <summary>Returns true if a capture should start now. Only one runs at a time.</summary>
    public bool TryBegin(TimeSpan now, out long ticket)
    {
        ticket = _version;
        if (!IsEnabled || _running is not null || _dueAt is not { } due || now < due)
        {
            return false;
        }

        _dueAt = null;
        _running = ticket;
        return true;
    }

    /// <summary>
    /// Ends the capture started with <paramref name="ticket"/>. Returns true if its result may be shown;
    /// false if it failed or something changed since it started.
    /// </summary>
    /// <param name="ticket">The ticket from <see cref="TryBegin"/>.</param>
    /// <param name="succeeded">Whether the capture produced something to show.</param>
    /// <param name="retry">Whether to try again although no further change was reported.</param>
    /// <param name="now">The current time.</param>
    public bool Complete(long ticket, bool succeeded, bool retry, TimeSpan now)
    {
        if (_running != ticket)
        {
            return false;
        }

        _running = null;
        if (!IsEnabled || ticket != _version)
        {
            return false;
        }

        IsContentValid = succeeded;
        if (retry)
        {
            _dueAt = now + QuietPeriod;
        }

        return succeeded;
    }
}
