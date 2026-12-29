// Whether a burst of parallel requests can overspend a budget. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

using Gateway.Core;

namespace Gateway.Measure;

/// <param name="HighestShare">The largest bill of any trial, as a share of the budget.</param>
public sealed record MethodResult(int Overspent, double[] OverspentRange, double HighestShare, double MedianShare);

/// <param name="Undercounted">Trials where the gateway thought less was spent than the provider billed.</param>
public sealed record BurstResult(
    int Trials, int Requests, decimal Budget, int Undercounted, MethodResult Gateway, MethodResult Control);

public static class Burst
{
    private const int Trials = 300;
    private const int Requests = 100;
    private const int WorstCasesInBudget = 10;
    private const int MaxTokens = 2_000;

    public static async Task<BurstResult> Measure()
    {
        await using var standIn = await StandIn.Start();
        using var http = new HttpClient { BaseAddress = standIn.Address };
        IProvider first = new StandInProvider("first", http, "/uneven");
        IProvider second = new StandInProvider("second", http, "/uneven");
        using var server = new RealServer(first, second);

        var example = Ask("trial-000-gateway");
        var budget = WorstCasesInBudget * StandIn.Price.Of(example.MostInputTokens(), MaxTokens);
        List<decimal> withGateway = [], withoutIt = [];
        var undercounted = 0;
        for (var trial = 0; trial < Trials; trial++)
        {
            var name = $"trial-{trial:000}-gateway";
            var (id, key) = server.AddApp(budget);
            await Together(() => server.Send(key, Ask(name)));
            withGateway.Add(standIn.BillFor(name));
            var counted = server.Gateway.Status(recent: 0).Apps.Single(app => app.Id == id).Spent;
            if (counted < standIn.BillFor(name)) undercounted++;
            server.Gateway.Apps.Remove(id);

            var control = $"trial-{trial:000}-control";
            var spent = new CheckThenAdd(budget);
            await Together(() => spent.Send(first, Ask(control)));
            withoutIt.Add(standIn.BillFor(control));
        }
        return new BurstResult(
            Trials, Requests, budget, undercounted, Judge(withGateway, budget), Judge(withoutIt, budget));
    }

    private static ChatRequest Ask(string bill) => new("test", [new("user", bill)], MaxTokens: MaxTokens, Cache: false);

    private static Task Together(Func<Task> send) =>
        Task.WhenAll(Enumerable.Range(0, Requests).Select(_ => Task.Run(send)));

    private static MethodResult Judge(List<decimal> bills, decimal budget)
    {
        var shares = bills.Select(bill => (double)(bill / budget)).ToArray();
        var overspent = bills.Count(bill => bill > budget);
        return new MethodResult(
            overspent, Stats.ShareRange(overspent, bills.Count), shares.Max(), Stats.Median(shares));
    }

    /// <summary>
    /// The obvious way to keep a budget, for comparison: look at what is spent, call, then add the cost.
    /// It shows that this test does catch overspending.
    /// </summary>
    private sealed class CheckThenAdd(decimal budget)
    {
        private readonly Lock gate = new();
        private decimal spent;

        public async Task Send(IProvider provider, ChatRequest request)
        {
            lock (gate)
            {
                if (spent >= budget) return;
            }
            try
            {
                var reply = await provider.Ask("stand-in", request, default);
                lock (gate) spent += StandIn.Price.Of(reply.InputTokens, reply.OutputTokens);
            }
            catch (ProviderException)
            {
                // Not billed, so there is nothing to add.
            }
        }
    }
}
