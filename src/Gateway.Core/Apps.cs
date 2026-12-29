// Applications and their keys. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace Gateway.Core;

public sealed record AppPolicy(
    string Name,
    decimal DailyBudget,
    int RequestsPerMinute,
    int Burst,
    IReadOnlyList<string> Models)
{
    public string? Problem()
    {
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 60) return "The name must have 1 to 60 characters.";
        if (DailyBudget is <= 0 or > 1_000_000) return "The daily budget must be above 0 and at most 1,000,000.";
        if (RequestsPerMinute is < 1 or > 100_000) return "Requests a minute must be between 1 and 100,000.";
        if (Burst is < 1 or > 100_000) return "The burst must be between 1 and 100,000.";
        return Models.Count == 0 ? "Allow at least one model." : null;
    }
}

public sealed record StoredApp(string Id, string KeyHash, AppPolicy Policy);

public static class AppKey
{
    private const string Prefix = "gw_";

    /// <summary>Makes a key from 32 bytes. The caller supplies them, so tests can use fixed ones.</summary>
    public static string From(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 32) throw new ArgumentException("A key needs at least 32 bytes.", nameof(bytes));
        return Prefix + Base64Url.EncodeToString(bytes);
    }

    /// <summary>
    /// A plain fast hash is enough here because a key is 256 random bits. A password would need a slow one.
    /// </summary>
    public static string Hash(string key) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
}

public sealed class App(StoredApp stored, TimeProvider time)
{
    public string Id => stored.Id;
    public AppPolicy Policy => stored.Policy;
    public TokenBucket Bucket { get; } = new(stored.Policy.Burst, stored.Policy.RequestsPerMinute / 60.0, time);
}

public sealed class AppRegistry
{
    private readonly ConcurrentDictionary<string, App> byHash = new();
    private readonly IGatewayStore store;
    private readonly TimeProvider time;
    private readonly Func<int, byte[]> randomBytes;

    public AppRegistry(IGatewayStore store, TimeProvider time, Func<int, byte[]> randomBytes)
    {
        (this.store, this.time, this.randomBytes) = (store, time, randomBytes);
        foreach (var saved in store.LoadApps()) byHash[saved.KeyHash] = new App(saved, time);
    }

    public IReadOnlyList<App> All => [.. byHash.Values.OrderBy(app => app.Policy.Name, StringComparer.Ordinal)];

    public App? Find(string? key) => key is null ? null : byHash.GetValueOrDefault(AppKey.Hash(key));

    /// <summary>Returns the key. This is the only time it exists outside the application that uses it.</summary>
    public (App App, string Key) Add(AppPolicy policy)
    {
        var key = AppKey.From(randomBytes(32));
        var stored = new StoredApp(Convert.ToHexStringLower(randomBytes(6)), AppKey.Hash(key), policy);
        store.SaveApp(stored);
        var app = new App(stored, time);
        byHash[stored.KeyHash] = app;
        return (app, key);
    }

    public bool Remove(string id)
    {
        var hash = byHash.FirstOrDefault(entry => entry.Value.Id == id).Key;
        if (hash is null) return false;
        store.RemoveApp(id);
        return byHash.TryRemove(hash, out _);
    }
}
