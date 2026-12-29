// The path of one request through the gateway. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;

namespace Gateway.Core;

public sealed record GatewayOptions
{
    public int FailuresToOpen { get; init; } = 3;
    public TimeSpan BreakerPause { get; init; } = TimeSpan.FromSeconds(30);
    public TimeSpan CacheLifetime { get; init; } = TimeSpan.FromMinutes(10);
    public int CacheCapacity { get; init; } = 1_000;

    /// <summary>Off by default, so the usage records never hold what people wrote.</summary>
    public bool KeepPrompts { get; init; }
}

public sealed class ModelGateway
{
    private sealed record Line(IProvider Provider, CircuitBreaker Breaker);

    /// <summary>One provider's result: an answer, or the reason there is none.</summary>
    private sealed record Attempt(ProviderReply? Reply, ProviderException? Problem);

    private readonly Dictionary<string, Route> routes;
    private readonly Dictionary<string, Line> lines;
    private readonly ConcurrentDictionary<string, Trace> running = new();
    private readonly BudgetLedger budget;
    private readonly ResponseCache cache;
    private readonly GatewayOptions options;
    private readonly IGatewayStore store;
    private readonly TimeProvider time;

    public ModelGateway(
        IEnumerable<Route> routes,
        IEnumerable<IProvider> providers,
        IGatewayStore store,
        GatewayOptions options,
        TimeProvider time,
        Func<int, byte[]>? randomBytes = null)
    {
        (this.options, this.store, this.time) = (options, store, time);
        this.routes = routes.ToDictionary(route => route.Name);
        lines = providers.ToDictionary(
            provider => provider.Name,
            provider => new Line(provider, new CircuitBreaker(options.FailuresToOpen, options.BreakerPause, time)));
        var unknown = this.routes.Values.SelectMany(route => route.Targets)
            .FirstOrDefault(target => !lines.ContainsKey(target.Provider));
        if (unknown is not null) throw new ArgumentException($"A route uses the unknown provider {unknown.Provider}.");
        Apps = new AppRegistry(store, time, randomBytes ?? RandomNumberGenerator.GetBytes);
        budget = new BudgetLedger(store, time);
        cache = new ResponseCache(options.CacheLifetime, options.CacheCapacity, time);
    }

    public AppRegistry Apps { get; }

    public IReadOnlyCollection<string> Models => routes.Keys;

    public async Task<GatewayResult> Send(string? key, ChatRequest request, CancellationToken cancel = default)
    {
        if (Apps.Find(key) is not { } app)
            return new GatewayResult("", Outcome.UnknownKey, "This key is missing or not known.", 0);
        if (request.Problem() is { } problem) return new GatewayResult("", Outcome.InvalidRequest, problem, 0);

        var trace = new Trace(app, request, options.KeepPrompts, time);
        running[trace.Id] = trace;
        var result = trace.Refuse(Outcome.Cancelled, "The request ended before an answer came.");
        try
        {
            result = await Handle(app, request, trace, cancel);
            return result;
        }
        finally
        {
            store.AddUsage(trace.Record(result));
            running.TryRemove(trace.Id, out _);
        }
    }

    public GatewayStatus Status(int recent = 60) => new(
        budget.Today,
        [.. Apps.All.Select(Describe)],
        [.. routes.Values],
        [.. lines.Values.Select(Describe)],
        [.. running.Values.Select(trace => trace.Snapshot()).OrderBy(request => request.Id, StringComparer.Ordinal)],
        store.RecentUsage(recent));

    private async Task<GatewayResult> Handle(App app, ChatRequest request, Trace trace, CancellationToken cancel)
    {
        if (!app.Policy.Models.Contains(request.Model) || !routes.TryGetValue(request.Model, out var route))
        {
            var refusal = $"The key for {app.Policy.Name} may not use \"{request.Model}\".";
            trace.Add(StepKind.KeyRefused, refusal);
            return trace.Refuse(Outcome.ModelNotAllowed, refusal);
        }
        trace.Add(StepKind.KeyAccepted, $"The key belongs to {app.Policy.Name}, which may use \"{route.Name}\".");

        if (!app.Bucket.TryTake(out var wait))
        {
            var refusal = $"Too many requests from this application. Try again in {Math.Ceiling(wait.TotalSeconds)} s.";
            trace.Add(StepKind.RateRefused, refusal);
            return trace.Refuse(Outcome.RateLimited, refusal, wait);
        }
        trace.Add(StepKind.RateAccepted, $"Within the limit of {app.Policy.RequestsPerMinute} requests a minute.");

        var cacheKey = ResponseCache.KeyFor(app.Id, request);
        if (request.Cache && cache.Find(cacheKey) is { } saved)
        {
            trace.Add(StepKind.CacheHit, "This application asked exactly this before. The saved answer costs nothing.");
            return trace.Reply(saved, fromCache: true);
        }
        if (request.Cache) trace.Add(StepKind.CacheMissed, "No saved answer to this exact request.");
        else trace.Add(StepKind.CacheSkipped, "The request asked for a new answer, so saved ones were ignored.");

        var result = await TryInOrder(app, route, request, trace, cancel);
        if (request.Cache && result.Answer is { Finish: not "declined" } answer) cache.Save(cacheKey, answer);
        return result;
    }

    private async Task<GatewayResult> TryInOrder(
        App app, Route route, ChatRequest request, Trace trace, CancellationToken cancel)
    {
        foreach (var target in route.Targets)
        {
            var line = lines[target.Provider];
            using var permit = line.Breaker.TryEnter();
            if (permit is null)
            {
                trace.Add(StepKind.ProviderSkipped, SkipReason(line), target.Provider);
                continue;
            }

            var worstCase = target.Price.Of(request.MostInputTokens(), request.MaxTokens);
            using var reservation = budget.TryReserve(app.Id, app.Policy.DailyBudget, worstCase);
            if (reservation is null) return RefuseForBudget(app, worstCase, trace);
            trace.Add(StepKind.BudgetReserved, $"Set aside {Money(worstCase)}, the most this can cost.");

            trace.Add(StepKind.ProviderCalled, $"Called {target.Model} at {target.Provider}.", target.Provider);
            var (reply, problem) = await Call(line.Provider, target, request, cancel);

            // Someone hanging up says nothing about the provider, so the breaker is not told.
            if (!cancel.IsCancellationRequested)
                permit.Report(worked: problem is null or { Failure: Failure.BadRequest });

            if (reply is not null) return Finish(target, reply, reservation, trace);
            Record(target, problem!, reservation, trace);
            cancel.ThrowIfCancellationRequested();
            if (problem!.Failure == Failure.BadRequest)
                return trace.Refuse(Outcome.RejectedByProvider, "The provider says this request is not valid.");
        }
        var wait = route.Targets.Min(target => lines[target.Provider].Breaker.Read().Wait);
        return trace.Refuse(Outcome.ProvidersUnavailable, "No provider could answer. Try again shortly.", wait);
    }

    /// <summary>The time limit holds even if the provider's code ignores cancellation.</summary>
    private async Task<Attempt> Call(IProvider provider, Target target, ChatRequest request, CancellationToken cancel)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        try
        {
            var limit = TimeSpan.FromMilliseconds(target.TimeoutMs);
            return new(await provider.Ask(target.Model, request, stop.Token).WaitAsync(limit, time, cancel), null);
        }
        catch (ProviderException problem)
        {
            return new(null, problem);
        }
        catch (TimeoutException slow)
        {
            await stop.CancelAsync();
            var limit = (target.TimeoutMs / 1000.0).ToString("0.#", CultureInfo.InvariantCulture);
            return new(null, new(Failure.TimedOut, $"No answer within {limit} s", slow));
        }
        catch (Exception fault)
        {
            var reason = cancel.IsCancellationRequested ? "The application hung up" : "The connection failed";
            return new(null, new(Failure.NoAnswer, reason, fault));
        }
    }

    private static GatewayResult Finish(
        Target target, ProviderReply reply, BudgetLedger.Reservation reservation, Trace trace)
    {
        var cost = target.Price.Of(reply.InputTokens, reply.OutputTokens);
        reservation.Settle(cost);
        trace.Charge(cost);
        trace.Add(
            StepKind.ProviderAnswered,
            $"{target.Provider} answered. It really cost {Money(cost)}, and the rest set aside is free again.",
            target.Provider);
        var answer = new Answer(
            reply.Text, target.Provider, target.Model, reply.InputTokens, reply.OutputTokens, reply.Finish);
        return trace.Reply(answer, fromCache: false);
    }

    private static void Record(
        Target target, ProviderException problem, BudgetLedger.Reservation reservation, Trace trace)
    {
        var mayBeBilled = problem.Failure is Failure.TimedOut or Failure.NoAnswer;
        var cost = mayBeBilled ? reservation.Amount : 0;
        reservation.Settle(cost);
        trace.Charge(cost);
        var money = mayBeBilled
            ? $"It may still be billed, so {Money(cost)} counts as spent."
            : "Nothing was charged.";
        var next = problem.Failure == Failure.BadRequest ? " Another provider would refuse it too." : "";
        trace.Add(StepKind.ProviderFailed, $"{target.Provider}: {problem.Message}. {money}{next}", target.Provider);
    }

    private GatewayResult RefuseForBudget(App app, decimal worstCase, Trace trace)
    {
        var (spent, reserved) = budget.Read(app.Id);
        var free = Math.Max(0, app.Policy.DailyBudget - spent - reserved);
        var text = $"This could cost {Money(worstCase)}, but only {Money(free)} of today's "
            + $"{Money(app.Policy.DailyBudget)} is free.";
        trace.Add(StepKind.BudgetRefused, text);
        return trace.Refuse(Outcome.BudgetExhausted, text);
    }

    private static string SkipReason(Line line)
    {
        var name = line.Provider.Name;
        var (state, _, wait) = line.Breaker.Read();
        return state == BreakerState.HalfOpen
            ? $"Skipped {name}. A trial call is checking whether it works again."
            : $"Skipped {name} after repeated failures. Next trial in {Math.Ceiling(wait.TotalSeconds)} s.";
    }

    private AppStatus Describe(App app)
    {
        var (spent, reserved) = budget.Read(app.Id);
        return new AppStatus(app.Id, app.Policy, spent, reserved, Math.Floor(app.Bucket.Level));
    }

    private static ProviderStatus Describe(Line line)
    {
        var (state, failures, wait) = line.Breaker.Read();
        var simulated = (line.Provider as SimulatedProvider)?.Settings;
        return new ProviderStatus(line.Provider.Name, state, failures, wait.TotalSeconds, simulated);
    }

    private static string Money(decimal amount) =>
        "$" + amount.ToString(amount >= 1 ? "0.00" : "0.0000", CultureInfo.InvariantCulture);
}
