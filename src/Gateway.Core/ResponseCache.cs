// Saved answers to identical requests. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

using System.Security.Cryptography;
using System.Text;

namespace Gateway.Core;

/// <summary>Answers live in memory only. The question is kept as a hash that includes the application.</summary>
public sealed class ResponseCache(TimeSpan lifetime, int capacity, TimeProvider time)
{
    private readonly Lock gate = new();
    private readonly Dictionary<string, (Answer Answer, DateTimeOffset Expires)> entries = [];
    private readonly Queue<(string Key, DateTimeOffset Expires)> oldestFirst = new();

    public Answer? Find(string key)
    {
        lock (gate)
        {
            return entries.TryGetValue(key, out var entry) && entry.Expires > time.GetUtcNow() ? entry.Answer : null;
        }
    }

    public void Save(string key, Answer answer)
    {
        lock (gate)
        {
            var now = time.GetUtcNow();
            entries[key] = (answer, now + lifetime);
            oldestFirst.Enqueue((key, now + lifetime));
            while (oldestFirst.TryPeek(out var oldest) && (oldest.Expires <= now || oldestFirst.Count > capacity))
            {
                oldestFirst.Dequeue();
                // The same question may have been saved again since, with a later expiry.
                if (entries.TryGetValue(oldest.Key, out var entry) && entry.Expires == oldest.Expires)
                    entries.Remove(oldest.Key);
            }
        }
    }

    /// <summary>Every part is written with its length, so two different requests cannot run together.</summary>
    public static string KeyFor(string app, ChatRequest request)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Add(app);
        Add(request.Model);
        Add(request.MaxTokens.ToString());
        Add(request.System is null ? "no system text" : "system text");
        Add(request.System ?? "");
        foreach (var message in request.Messages)
        {
            Add(message.Role);
            Add(message.Content);
        }
        return Convert.ToHexString(hash.GetHashAndReset());

        void Add(string part)
        {
            var bytes = Encoding.UTF8.GetBytes(part);
            hash.AppendData(BitConverter.GetBytes(bytes.Length));
            hash.AppendData(bytes);
        }
    }
}
