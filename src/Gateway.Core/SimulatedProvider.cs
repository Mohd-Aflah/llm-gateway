// A pretend provider for the demo, the tests and the measurements. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

namespace Gateway.Core;

public enum SimulatedFault
{
    None,
    ServerError,
    RateLimited,
    Hangs,
    RejectsRequest,
}

/// <param name="FaultShare">How many calls the fault affects, from 0 (none) to 1 (all).</param>
public sealed record SimulatedSettings(
    int DelayMs = 400,
    SimulatedFault Fault = SimulatedFault.None,
    double FaultShare = 1)
{
    public string? Problem()
    {
        if (DelayMs is < 0 or > 60_000) return "The delay must be between 0 and 60,000 milliseconds.";
        return FaultShare is >= 0 and <= 1 ? null : "The share of failing calls must be between 0 and 1.";
    }
}

/// <summary>No model is called. The reply is a fixed sentence and the token counts are made up.</summary>
public sealed class SimulatedProvider(string name, SimulatedSettings settings, TimeProvider time, Random random)
    : IProvider
{
    private readonly Lock gate = new();

    public string Name => name;

    public SimulatedSettings Settings { get; set; } = settings;

    public async Task<ProviderReply> Ask(string model, ChatRequest request, CancellationToken cancel)
    {
        var now = Settings;
        var (chance, length) = Draw(request.MaxTokens);
        var fault = chance < now.FaultShare ? now.Fault : SimulatedFault.None;
        await Task.Delay(fault == SimulatedFault.Hangs ? Timeout.InfiniteTimeSpan : Delay(now), time, cancel);
        return fault switch
        {
            SimulatedFault.ServerError => throw new ProviderException(Failure.ServerError, "Server error (500)"),
            SimulatedFault.RateLimited => throw new ProviderException(Failure.RateLimited, "Too many requests (429)"),
            SimulatedFault.RejectsRequest => throw new ProviderException(Failure.BadRequest, "Bad request (400)"),
            _ => new ProviderReply(
                $"This is a simulated reply from {model} at {name}. No language model was called.",
                request.MostInputTokens() / 4,
                length,
                length == request.MaxTokens ? "length" : "complete"),
        };
    }

    private static TimeSpan Delay(SimulatedSettings settings) => TimeSpan.FromMilliseconds(settings.DelayMs);

    private (double Chance, int Length) Draw(int maxTokens)
    {
        // A Random with a fixed seed is not safe to share between threads.
        lock (gate) return (random.NextDouble(), random.Next(1, maxTokens + 1));
    }
}
