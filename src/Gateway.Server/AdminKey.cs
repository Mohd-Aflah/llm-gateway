// The one key that opens the admin address. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

using System.Security.Cryptography;
using System.Text;

namespace Gateway.Server;

public sealed class AdminKey
{
    public const string Variable = "GATEWAY_ADMIN_KEY";
    private const int Shortest = 16;
    private readonly byte[]? hash;

    /// <summary>Without a key the admin address stays shut.</summary>
    public AdminKey(string? key)
    {
        if (string.IsNullOrEmpty(key)) return;
        if (key.Length < Shortest)
            throw new InvalidOperationException($"{Variable} must have at least {Shortest} characters.");
        hash = Hash(key);
    }

    public bool Opens(string? given) =>
        hash is not null && given is not null && CryptographicOperations.FixedTimeEquals(hash, Hash(given));

    private static byte[] Hash(string key) => SHA256.HashData(Encoding.UTF8.GetBytes(key));
}
