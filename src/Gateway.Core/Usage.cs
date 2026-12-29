// What the gateway decided for each request, and why. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

namespace Gateway.Core;

public enum Outcome
{
    Answered,
    InvalidRequest,
    UnknownKey,
    ModelNotAllowed,
    RateLimited,
    BudgetExhausted,

    /// <summary>A provider said the request itself is wrong.</summary>
    RejectedByProvider,
    ProvidersUnavailable,

    /// <summary>The application hung up before the answer came.</summary>
    Cancelled,
}

public enum StepKind
{
    KeyAccepted,
    KeyRefused,
    RateAccepted,
    RateRefused,
    CacheMissed,
    CacheHit,
    CacheSkipped,
    BudgetReserved,
    BudgetRefused,
    ProviderSkipped,
    ProviderCalled,
    ProviderFailed,
    ProviderAnswered,
}

/// <param name="AtMs">Milliseconds since the request arrived.</param>
/// <param name="Provider">The provider this step is about, if any.</param>
public sealed record Step(StepKind Kind, int AtMs, string Text, string? Provider = null);

public sealed record Answer(
    string Text,
    string Provider,
    string ProviderModel,
    long InputTokens,
    long OutputTokens,
    string Finish);

public sealed record GatewayResult(
    string Id,
    Outcome Outcome,
    string Message,
    decimal Cost,
    bool FromCache = false,
    Answer? Answer = null,
    double? RetryAfterSeconds = null);

/// <param name="Cost">What was charged to the budget, including calls that failed but may still be billed.</param>
/// <param name="Prompt">Empty unless the gateway is told to keep prompts.</param>
public sealed record UsageRecord(
    string Id,
    DateTimeOffset At,
    string App,
    string Model,
    Outcome Outcome,
    string Message,
    bool FromCache,
    string? Provider,
    string? ProviderModel,
    long InputTokens,
    long OutputTokens,
    decimal Cost,
    int Milliseconds,
    IReadOnlyList<Step> Steps,
    string? Prompt = null);

/// <summary>Collects the steps of one request while it runs.</summary>
internal sealed class Trace(App app, ChatRequest request, bool keepPrompt, TimeProvider time)
{
    private readonly Lock gate = new();
    private readonly long started = time.GetTimestamp();
    private readonly DateTimeOffset at = time.GetUtcNow();
    private readonly List<Step> steps = [];
    private decimal cost;

    public string Id { get; } = Guid.CreateVersion7().ToString("N");

    private int Elapsed => (int)time.GetElapsedTime(started).TotalMilliseconds;

    public void Add(StepKind kind, string text, string? provider = null)
    {
        lock (gate) steps.Add(new Step(kind, Elapsed, text, provider));
    }

    public void Charge(decimal amount)
    {
        lock (gate) cost += amount;
    }

    public GatewayResult Refuse(Outcome outcome, string message, TimeSpan? retryAfter = null)
    {
        lock (gate) return new GatewayResult(Id, outcome, message, cost, RetryAfterSeconds: retryAfter?.TotalSeconds);
    }

    public GatewayResult Reply(Answer answer, bool fromCache)
    {
        lock (gate) return new GatewayResult(Id, Outcome.Answered, "Answered", cost, fromCache, answer);
    }

    public RunningRequest Snapshot()
    {
        lock (gate) return new RunningRequest(Id, app.Policy.Name, request.Model, [.. steps]);
    }

    public UsageRecord Record(GatewayResult result)
    {
        var answer = result.Answer;
        var prompt = keepPrompt ? string.Join("\n", request.Messages.Select(m => $"{m.Role}: {m.Content}")) : null;
        lock (gate)
        {
            return new UsageRecord(
                Id, at, app.Policy.Name, request.Model, result.Outcome, result.Message, result.FromCache,
                answer?.Provider, answer?.ProviderModel, answer?.InputTokens ?? 0, answer?.OutputTokens ?? 0,
                cost, Elapsed, [.. steps], prompt);
        }
    }
}
