// Rate limit for one application. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

namespace Gateway.Core;

/// <summary>Holds up to <paramref name="capacity"/> requests and refills steadily.</summary>
public sealed class TokenBucket(int capacity, double perSecond, TimeProvider time)
{
    private readonly Lock gate = new();
    private double level = capacity;
    private long filledAt = time.GetTimestamp();

    public double Level
    {
        get
        {
            lock (gate)
            {
                Refill();
                return level;
            }
        }
    }

    /// <summary>Takes one request. When none is left, says how long until the next one.</summary>
    public bool TryTake(out TimeSpan wait)
    {
        lock (gate)
        {
            Refill();
            if (level >= 1)
            {
                level -= 1;
                wait = TimeSpan.Zero;
                return true;
            }
            wait = TimeSpan.FromSeconds((1 - level) / perSecond);
            return false;
        }
    }

    private void Refill()
    {
        var now = time.GetTimestamp();
        level = Math.Min(capacity, level + time.GetElapsedTime(filledAt, now).TotalSeconds * perSecond);
        filledAt = now;
    }
}
