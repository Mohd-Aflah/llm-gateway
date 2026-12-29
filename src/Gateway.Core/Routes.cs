// Which provider models stand behind each public name. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

namespace Gateway.Core;

/// <summary>US dollars for a million tokens, read and written.</summary>
public sealed record Price(decimal Input, decimal Output)
{
    public decimal Of(long inputTokens, long outputTokens) =>
        (inputTokens * Input + outputTokens * Output) / 1_000_000m;
}

public sealed record Target(string Provider, string Model, Price Price, int TimeoutMs = 30_000);

/// <summary>The targets are tried in this order.</summary>
public sealed record Route(string Name, IReadOnlyList<Target> Targets);
