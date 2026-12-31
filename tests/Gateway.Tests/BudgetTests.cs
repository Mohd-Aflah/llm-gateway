using Gateway.Core;

namespace Gateway.Tests;

public class BudgetTests
{
    [Fact]
    public async Task Spending_is_the_real_cost_not_the_worst_case()
    {
        var world = new World();
        var result = await world.Send();
        Assert.Equal(World.RealCost, result.Cost);
        Assert.Equal(World.RealCost, world.Status.Spent);
        Assert.Equal(0, world.Status.Reserved);
    }

    [Fact]
    public async Task Money_is_set_aside_while_the_call_runs()
    {
        var world = new World();
        var answer = new TaskCompletionSource<ProviderReply>();
        world.First.Answer = _ => answer.Task;
        var request = World.Ask();
        var sending = world.Send(request);
        Assert.Equal(World.WorstCase(request), world.Status.Reserved);
        Assert.Equal(0, world.Status.Spent);
        answer.SetResult(new ProviderReply("done", 10, 10, "complete"));
        await sending;
        Assert.Equal((0.00002m, 0m), (world.Status.Spent, world.Status.Reserved));
    }

    [Fact]
    public async Task A_request_that_might_not_fit_is_refused_without_a_call()
    {
        var request = World.Ask();
        var world = new World(budget: World.WorstCase(request) - 0.000001m);
        var result = await world.Send(request);
        Assert.Equal(Outcome.BudgetExhausted, result.Outcome);
        Assert.Equal(0, world.First.Calls);
        Assert.Equal(Outcome.Answered, (await new World(World.WorstCase(request)).Send(request)).Outcome);
    }

    [Fact]
    public async Task Parallel_requests_never_overspend()
    {
        var request = World.Ask();
        // Room for 20 worst cases. Each really costs less than half, so later waves fit more.
        var budget = 20 * World.WorstCase(request);
        var world = new World(budget);
        decimal billed = 0;
        var gate = new Lock();
        var together = new Barrier(32);
        world.First.Answer = async _ =>
        {
            await Task.Delay(Random.Shared.Next(0, 3));
            var tokens = Random.Shared.Next(1, 2_000);
            lock (gate) billed += tokens / 1_000_000m;
            return new ProviderReply("ok", 0, tokens, "complete");
        };

        var threads = Enumerable.Range(0, 32).Select(_ => Task.Factory.StartNew(
            () =>
            {
                together.SignalAndWait();
                for (var i = 0; i < 20; i++)
                {
                    world.Send(request).GetAwaiter().GetResult();
                    var now = world.Status;
                    Assert.True(now.Spent + now.Reserved <= budget, $"{now.Spent} + {now.Reserved} > {budget}");
                }
            },
            TaskCreationOptions.LongRunning));
        await Task.WhenAll(threads);
        while ((await world.Send(request)).Outcome == Outcome.Answered)
        {
        }

        Assert.Equal(billed, world.Status.Spent);
        Assert.Equal(0, world.Status.Reserved);
        Assert.InRange(billed, budget - World.WorstCase(request), budget);
        Assert.Contains(world.Gateway.Status().Recent, record => record.Outcome == Outcome.BudgetExhausted);
    }

    [Theory]
    [InlineData(Failure.ServerError, false)]
    [InlineData(Failure.RateLimited, false)]
    [InlineData(Failure.Unreachable, false)]
    [InlineData(Failure.NoAnswer, true)]
    public async Task Only_calls_that_may_be_billed_cost_money_when_they_fail(Failure failure, bool costs)
    {
        var world = new World();
        world.First.Answer = Scripted.Fails(failure);
        var request = World.Ask();
        var result = await world.Send(request);
        var lost = costs ? World.WorstCase(request) : 0;
        Assert.Equal("from second", result.Answer?.Text);
        Assert.Equal(World.RealCost + lost, result.Cost);
        Assert.Equal(World.RealCost + lost, world.Status.Spent);
    }

    [Fact]
    public async Task The_next_provider_is_not_called_when_a_failed_call_used_up_the_budget()
    {
        var request = World.Ask();
        var world = new World(World.WorstCase(request) * 1.5m);
        world.First.Answer = Scripted.Fails(Failure.NoAnswer);
        var result = await world.Send(request);
        Assert.Equal((Outcome.BudgetExhausted, World.WorstCase(request)), (result.Outcome, result.Cost));
        Assert.Equal(0, world.Second.Calls);
        Assert.Equal((World.WorstCase(request), 0m), (world.Status.Spent, world.Status.Reserved));
    }

    [Fact]
    public async Task Hanging_up_counts_the_worst_case_and_is_recorded()
    {
        var world = new World();
        world.First.Answer = Scripted.Hangs;
        using var stop = new CancellationTokenSource();
        var request = World.Ask();
        var sending = world.Send(request, stop.Token);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sending);
        Assert.Equal(World.WorstCase(request), world.Status.Spent);
        Assert.Equal((Outcome.Cancelled, World.WorstCase(request)), (world.Last.Outcome, world.Last.Cost));
        Assert.Equal(0, world.Second.Calls);
    }

    [Fact]
    public async Task A_new_day_brings_a_new_budget_and_late_costs_stay_with_the_old_one()
    {
        var request = World.Ask();
        var world = new World(World.WorstCase(request));
        var late = new TaskCompletionSource<ProviderReply>();
        world.First.Answer = _ => late.Task;
        var sending = world.Send(request);
        Assert.Equal(Outcome.BudgetExhausted, (await world.Send(request)).Outcome);

        // Setting the clock, unlike letting time pass, does not run into the time limit of the call.
        world.Clock.AdjustTime(new DateTimeOffset(2026, 5, 2, 0, 0, 1, TimeSpan.Zero));
        late.SetResult(new ProviderReply("late", 1_000, 1_000, "complete"));
        await sending;
        Assert.Equal((0m, 0m), (world.Status.Spent, world.Status.Reserved));
        world.First.Answer = Scripted.Works();
        Assert.Equal(Outcome.Answered, (await world.Send(request)).Outcome);
    }

    [Fact]
    public void A_reservation_cannot_be_settled_twice()
    {
        var world = new World();
        var ledger = new BudgetLedger(world.Store, world.Clock);
        var reservation = ledger.TryReserve("app", 1, 0.5m)!;
        reservation.Settle(0.1m);
        Assert.Throws<InvalidOperationException>(() => reservation.Settle(0.1m));
        reservation.Dispose();
        Assert.Equal((0.1m, 0m), ledger.Read("app"));
    }

    [Fact]
    public void The_input_limit_counts_bytes_not_letters()
    {
        var plain = World.Ask("aaaa").MostInputTokens();
        Assert.Equal(plain + 8, World.Ask("അആഇഈ").MostInputTokens());
    }
}
