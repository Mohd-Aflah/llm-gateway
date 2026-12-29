// Stops calling a provider that keeps failing. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

namespace Gateway.Core;

public enum BreakerState
{
    /// <summary>Calls go through.</summary>
    Closed,

    /// <summary>Calls are held back until the pause ends.</summary>
    Open,

    /// <summary>One trial call is allowed. Its result decides what happens next.</summary>
    HalfOpen,
}

public sealed class CircuitBreaker(int failuresToOpen, TimeSpan pause, TimeProvider time)
{
    private readonly Lock gate = new();
    private BreakerState state;
    private int failures;
    private long openedAt;
    private int round;

    public (BreakerState State, int Failures, TimeSpan Wait) Read()
    {
        lock (gate) return (state, failures, Wait());
    }

    /// <summary>Asks to make a call. Null means the provider is being left alone.</summary>
    public Permit? TryEnter()
    {
        lock (gate)
        {
            if (state == BreakerState.HalfOpen || Wait() > TimeSpan.Zero) return null;
            if (state == BreakerState.Open) Move(BreakerState.HalfOpen);
            return new Permit(this, round);
        }
    }

    private TimeSpan Wait()
    {
        if (state != BreakerState.Open) return TimeSpan.Zero;
        var left = pause - time.GetElapsedTime(openedAt);
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    private void Move(BreakerState next)
    {
        state = next;
        round++;
        if (next == BreakerState.Open) openedAt = time.GetTimestamp();
        if (next == BreakerState.Closed) failures = 0;
    }

    private void Report(int startedIn, bool worked)
    {
        lock (gate)
        {
            // A slow call from before the last change says nothing about the provider now.
            if (startedIn != round) return;
            failures = worked ? 0 : failures + 1;
            if (worked && state == BreakerState.HalfOpen) Move(BreakerState.Closed);
            else if (!worked && (state == BreakerState.HalfOpen || failures >= failuresToOpen)) Move(BreakerState.Open);
        }
    }

    private void GiveBack(int startedIn)
    {
        lock (gate)
        {
            if (startedIn != round || state != BreakerState.HalfOpen) return;
            // The trial never happened. Open again with the pause already over, so the next call is the trial.
            Move(BreakerState.Open);
            openedAt = time.GetTimestamp() - (long)(pause.TotalSeconds * time.TimestampFrequency);
        }
    }

    /// <summary>Leave to make one call. Disposing it without a result hands it back.</summary>
    public sealed class Permit(CircuitBreaker breaker, int round) : IDisposable
    {
        private bool reported;

        public void Report(bool worked)
        {
            reported = true;
            breaker.Report(round, worked);
        }

        public void Dispose()
        {
            if (!reported) breaker.GiveBack(round);
        }
    }
}
