// What an application sends. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

using System.Text;

namespace Gateway.Core;

public sealed record ChatMessage(string Role, string Content);

/// <param name="Model">A public name such as "fast". The gateway decides which provider model answers.</param>
/// <param name="MaxTokens">The longest reply allowed. It also limits what the request can cost.</param>
/// <param name="Cache">False asks for a new answer even when a saved one exists.</param>
public sealed record ChatRequest(
    string Model,
    IReadOnlyList<ChatMessage> Messages,
    string? System = null,
    int MaxTokens = 1024,
    bool Cache = true)
{
    public const int LongestReply = 16_000;
    public const int MostMessages = 100;
    public const int MostCharacters = 200_000;

    /// <summary>Explains what is wrong with the request, or returns null when it can be used.</summary>
    public string? Problem()
    {
        if (string.IsNullOrWhiteSpace(Model)) return "Say which model to use.";
        if (MaxTokens is < 1 or > LongestReply) return $"maxTokens must be between 1 and {LongestReply}.";
        if (Messages.Count is 0 or > MostMessages) return $"Send between 1 and {MostMessages} messages.";
        // JSON can hold a null here, whatever the type says.
        if (Messages.Any(m => m?.Role is not ("user" or "assistant"))) return "Each role must be user or assistant.";
        if (Messages.Any(m => string.IsNullOrWhiteSpace(m.Content))) return "Each message needs some content.";
        if (Messages[^1].Role != "user") return "The last message must come from the user.";
        var length = (System?.Length ?? 0) + Messages.Sum(m => m.Content.Length);
        return length > MostCharacters ? $"The messages are longer than {MostCharacters} characters in total." : null;
    }

    /// <summary>
    /// The most input tokens this could be. A token stands for at least one byte of text,
    /// so the byte count is a safe limit. The extra covers the markers providers put around messages.
    /// </summary>
    public int MostInputTokens() =>
        64 + Encoding.UTF8.GetByteCount(System ?? "")
        + Messages.Sum(m => 16 + Encoding.UTF8.GetByteCount(m.Content));
}
