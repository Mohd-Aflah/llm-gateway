// Shared pieces for the tests. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

using Gateway.Core;
using Microsoft.Extensions.Time.Testing;

namespace Gateway.Tests;

/// <summary>A provider whose answers the test decides.</summary>
public sealed class Scripted(string name, Func<CancellationToken, Task<ProviderReply>> answer) : IProvider
{
    private int calls;

    public string Name => name;
    public int Calls => calls;
    public Func<CancellationToken, Task<ProviderReply>> Answer { get; set; } = answer;

    public Task<ProviderReply> Ask(string model, ChatRequest request, CancellationToken cancel)
    {
        Interlocked.Increment(ref calls);
        return Answer(cancel);
    }

    /// <summary>1,000 tokens each way, which costs $0.002 at the test price.</summary>
    public static Func<CancellationToken, Task<ProviderReply>> Works(string text = "hello") =>
        _ => Task.FromResult(new ProviderReply(text, 1_000, 1_000, "complete"));

    public static Func<CancellationToken, Task<ProviderReply>> Fails(Failure failure) =>
        _ => Task.FromException<ProviderReply>(new ProviderException(failure, "test failure"));

    public static async Task<ProviderReply> Hangs(CancellationToken cancel)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, cancel);
        throw new InvalidOperationException("Not reached");
    }
}

/// <summary>A gateway with two scripted providers, one application and a clock the test moves.</summary>
public sealed class World
{
    public const decimal RealCost = 0.002m;

    public World(decimal budget = 1, int burst = 1_000, GatewayOptions? options = null, IGatewayStore? store = null)
    {
        Store = store ?? new MemoryStore();
        Gateway = new ModelGateway(
            [new Route("fast", [Target("first"), Target("second")]), new Route("other", [Target("second")])],
            [First, Second],
            Store,
            options ?? new GatewayOptions(),
            Clock);
        (App, Key) = Gateway.Apps.Add(Policy("Shop", budget, burst));
    }

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 5, 1, 12, 0, 0, TimeSpan.Zero));
    public Scripted First { get; } = new("first", Scripted.Works("from first"));
    public Scripted Second { get; } = new("second", Scripted.Works("from second"));
    public IGatewayStore Store { get; }
    public ModelGateway Gateway { get; }
    public App App { get; }
    public string Key { get; }
    public AppStatus Status => Gateway.Status().Apps.Single(app => app.Id == App.Id);
    public UsageRecord Last => Gateway.Status().Recent[0];

    public static AppPolicy Policy(string name, decimal budget = 1, int burst = 1_000) =>
        new(name, budget, RequestsPerMinute: 60, burst, ["fast"]);

    public static ChatRequest Ask(string text = "hi", bool cache = false, int maxTokens = 2_000) =>
        new("fast", [new ChatMessage("user", text)], MaxTokens: maxTokens, Cache: cache);

    /// <summary>The most that <see cref="Ask"/> can cost at the test price.</summary>
    public static decimal WorstCase(ChatRequest request) =>
        (request.MostInputTokens() + request.MaxTokens) / 1_000_000m;

    public Task<GatewayResult> Send(ChatRequest? request = null, CancellationToken cancel = default) =>
        Gateway.Send(Key, request ?? Ask(), cancel);

    private static Target Target(string provider) => new(provider, provider + "-model", new Price(1, 1), 1_000);
}
