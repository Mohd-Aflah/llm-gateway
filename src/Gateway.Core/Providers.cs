// What the gateway needs from a model provider. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

namespace Gateway.Core;

public interface IProvider
{
    string Name { get; }

    /// <exception cref="ProviderException">The provider could not or would not answer.</exception>
    Task<ProviderReply> Ask(string model, ChatRequest request, CancellationToken cancel);
}

/// <param name="Finish">"complete", "length" when it hit the limit, or "declined" when the model refused.</param>
public sealed record ProviderReply(string Text, long InputTokens, long OutputTokens, string Finish);

public enum Failure
{
    RateLimited,
    ServerError,

    /// <summary>The gateway's own key, permission or model name is wrong. The application did nothing wrong.</summary>
    Misconfigured,

    /// <summary>No connection was made, so nothing can have been billed.</summary>
    Unreachable,

    /// <summary>The request was sent but no answer came back. It may still be billed.</summary>
    NoAnswer,
    TimedOut,

    /// <summary>The provider says the request itself is wrong. Another provider would be a waste.</summary>
    BadRequest,
}

public sealed class ProviderException(Failure failure, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public Failure Failure => failure;

    /// <summary>Sorts an HTTP error status by whose fault it is.</summary>
    public static Failure FromStatus(int status) => status switch
    {
        400 or 413 or 422 => Failure.BadRequest,
        429 => Failure.RateLimited,
        408 or 409 => Failure.ServerError,
        >= 400 and < 500 => Failure.Misconfigured,
        _ => Failure.ServerError,
    };
}
