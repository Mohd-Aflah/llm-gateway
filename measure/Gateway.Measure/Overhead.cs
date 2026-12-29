// How much time the gateway adds to a call. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

using System.Diagnostics;
using Gateway.Core;

namespace Gateway.Measure;

/// <param name="Inside">The time inside the gateway's own code, without any HTTP.</param>
public sealed record OverheadResult(
    int Pairs, Spread Direct, Spread Gateway, Spread Added, double[] RoundMedians, Spread Inside);

public static class Overhead
{
    private const int Rounds = 5;
    private const int WarmUp = 5_000;
    private const int PairsPerRound = 2_000;
    private static readonly ChatRequest Request = new(
        "test", [new("user", new string('a', 1_000))], MaxTokens: 100, Cache: false);

    public static async Task<OverheadResult> Measure()
    {
        List<double> direct = [], through = [], added = [], inside = [], medians = [];
        for (var round = 0; round < Rounds; round++)
        {
            var before = added.Count;
            await Round(direct, through, added);
            await InsideRound(inside);
            medians.Add(Stats.Median(added.Skip(before)));
        }
        return new OverheadResult(
            added.Count, Stats.Describe(direct), Stats.Describe(through), Stats.Describe(added), [.. medians],
            Stats.Describe(inside));
    }

    /// <summary>Each direct call is paired with one through the gateway, and they take turns going first.</summary>
    private static async Task Round(List<double> direct, List<double> through, List<double> added)
    {
        await using var standIn = await StandIn.Start();
        using var toProvider = new HttpClient { BaseAddress = standIn.Address };
        using var fromClient = new HttpClient { BaseAddress = standIn.Address };
        using var server = new RealServer(new StandInProvider("stand-in", toProvider, "/instant"));
        var provider = new StandInProvider("direct", fromClient, "/instant");
        var (_, key) = server.AddApp(1_000_000);

        Func<Task> alone = () => provider.Ask("stand-in", Request, default);
        Func<Task> together = async () =>
        {
            var status = await server.Send(key, Request);
            if (status != 200) throw new InvalidOperationException($"The gateway answered with {status}.");
        };
        for (var i = 0; i < WarmUp + PairsPerRound; i++)
        {
            double a, b;
            if (i % 2 == 0) (a, b) = (await Time(alone), await Time(together));
            else (b, a) = (await Time(together), await Time(alone));
            if (i < WarmUp) continue;
            direct.Add(a);
            through.Add(b);
            added.Add(b - a);
        }
    }

    private static async Task InsideRound(List<double> inside)
    {
        using var server = new RealServer(new InstantProvider());
        var (_, key) = server.AddApp(1_000_000);
        for (var i = 0; i < WarmUp + PairsPerRound; i++)
        {
            var time = await Time(() => server.Gateway.Send(key, Request));
            if (i >= WarmUp) inside.Add(time);
        }
    }

    private static async Task<double> Time(Func<Task> work)
    {
        var started = Stopwatch.GetTimestamp();
        await work();
        return Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }

    private sealed class InstantProvider : IProvider
    {
        public string Name => "instant";

        public Task<ProviderReply> Ask(string model, ChatRequest request, CancellationToken cancel) =>
            Task.FromResult(new ProviderReply("ok", 1_000, 10, "complete"));
    }
}
