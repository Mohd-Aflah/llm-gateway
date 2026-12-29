// What has to survive a restart. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

using System.Collections.Concurrent;

namespace Gateway.Core;

public interface IGatewayStore
{
    IReadOnlyList<StoredApp> LoadApps();
    void SaveApp(StoredApp app);
    void RemoveApp(string id);

    /// <summary>Notes the most a call can cost before it is made. Returns a number to settle it with.</summary>
    long OpenCharge(string app, DateOnly day, decimal worstCase);
    void SettleCharge(long id, decimal cost);

    /// <summary>What each application spent that day. A charge that was never settled counts in full.</summary>
    IReadOnlyDictionary<string, decimal> ChargesOn(DateOnly day);

    void AddUsage(UsageRecord record);
    IReadOnlyList<UsageRecord> RecentUsage(int count);
}

/// <summary>Keeps everything in memory, for the browser demo and the tests. A restart forgets it all.</summary>
public sealed class MemoryStore : IGatewayStore
{
    private const int MostRecords = 500;
    private readonly ConcurrentDictionary<string, StoredApp> apps = new();
    private readonly ConcurrentDictionary<long, (string App, DateOnly Day, decimal Amount)> charges = new();
    private readonly ConcurrentQueue<UsageRecord> usage = new();
    private long lastCharge;

    public IReadOnlyList<StoredApp> LoadApps() => [.. apps.Values];

    public void SaveApp(StoredApp app) => apps[app.Id] = app;

    public void RemoveApp(string id) => apps.TryRemove(id, out _);

    public long OpenCharge(string app, DateOnly day, decimal worstCase)
    {
        var id = Interlocked.Increment(ref lastCharge);
        charges[id] = (app, day, worstCase);
        return id;
    }

    public void SettleCharge(long id, decimal cost) => charges[id] = charges[id] with { Amount = cost };

    public IReadOnlyDictionary<string, decimal> ChargesOn(DateOnly day) => charges.Values
        .Where(charge => charge.Day == day)
        .GroupBy(charge => charge.App)
        .ToDictionary(group => group.Key, group => group.Sum(charge => charge.Amount));

    public void AddUsage(UsageRecord record)
    {
        usage.Enqueue(record);
        while (usage.Count > MostRecords) usage.TryDequeue(out _);
    }

    public IReadOnlyList<UsageRecord> RecentUsage(int count) => [.. usage.Reverse().Take(count)];
}
