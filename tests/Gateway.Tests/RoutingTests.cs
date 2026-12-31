using Gateway.Core;

namespace Gateway.Tests;

public class RoutingTests
{
    [Theory]
    [InlineData(Failure.RateLimited)]
    [InlineData(Failure.ServerError)]
    [InlineData(Failure.Misconfigured)]
    [InlineData(Failure.Unreachable)]
    public async Task Another_provider_answers_when_the_first_fails(Failure failure)
    {
        var world = new World();
        world.First.Answer = Scripted.Fails(failure);
        var result = await world.Send();
        Assert.Equal("second", result.Answer?.Provider);
        Assert.Contains(world.Last.Steps, step => step is { Kind: StepKind.ProviderFailed, Provider: "first" });
    }

    [Fact]
    public async Task A_request_the_provider_calls_wrong_is_not_sent_elsewhere()
    {
        var world = new World();
        world.First.Answer = Scripted.Fails(Failure.BadRequest);
        for (var i = 0; i < 5; i++) Assert.Equal(Outcome.RejectedByProvider, (await world.Send()).Outcome);
        Assert.Equal(0, world.Second.Calls);
        // The provider did answer, so its breaker must not open.
        Assert.Equal(5, world.First.Calls);
    }

    [Theory]
    [InlineData(400, Failure.BadRequest)]
    [InlineData(413, Failure.BadRequest)]
    [InlineData(422, Failure.BadRequest)]
    [InlineData(401, Failure.Misconfigured)]
    [InlineData(404, Failure.Misconfigured)]
    [InlineData(408, Failure.ServerError)]
    [InlineData(429, Failure.RateLimited)]
    [InlineData(500, Failure.ServerError)]
    [InlineData(529, Failure.ServerError)]
    public void Error_statuses_are_sorted_by_whose_fault_they_are(int status, Failure failure) =>
        Assert.Equal(failure, ProviderException.FromStatus(status));

    [Fact]
    public async Task A_slow_provider_is_given_up_even_if_it_ignores_cancellation()
    {
        var world = new World();
        world.First.Answer = _ => new TaskCompletionSource<ProviderReply>().Task;
        var request = World.Ask();
        var sending = world.Send(request);
        world.Clock.Advance(TimeSpan.FromMilliseconds(999));
        Assert.False(sending.IsCompleted);
        world.Clock.Advance(TimeSpan.FromMilliseconds(1));
        var result = await sending;
        Assert.Equal("second", result.Answer?.Provider);
        Assert.Equal(World.WorstCase(request) + World.RealCost, result.Cost);
    }

    [Fact]
    public async Task When_every_provider_fails_the_application_is_told()
    {
        var world = new World();
        world.First.Answer = world.Second.Answer = Scripted.Fails(Failure.ServerError);
        var result = await world.Send();
        Assert.Equal((Outcome.ProvidersUnavailable, 0m), (result.Outcome, result.Cost));
    }

    [Fact]
    public async Task A_failing_provider_is_left_alone_then_tried_once()
    {
        var world = new World();
        world.First.Answer = Scripted.Fails(Failure.ServerError);
        for (var i = 0; i < 5; i++) await world.Send();
        Assert.Equal(3, world.First.Calls);
        Assert.Contains(world.Last.Steps, step => step is { Kind: StepKind.ProviderSkipped, Provider: "first" });

        world.Clock.Advance(TimeSpan.FromSeconds(30));
        world.First.Answer = Scripted.Works("back");
        Assert.Equal("back", (await world.Send()).Answer?.Text);
        Assert.Equal(BreakerState.Closed, world.Gateway.Status().Providers[0].State);
    }

    [Fact]
    public async Task A_trial_that_the_budget_refuses_does_not_lock_the_provider_out()
    {
        var request = World.Ask();
        var world = new World(World.WorstCase(request) * 1.5m);
        world.First.Answer = Scripted.Fails(Failure.ServerError);
        world.Second.Answer = Scripted.Fails(Failure.ServerError);
        for (var i = 0; i < 3; i++) await world.Send(request);
        world.Clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(Outcome.BudgetExhausted, (await world.Send(World.Ask(maxTokens: 9_000))).Outcome);
        world.First.Answer = Scripted.Works();
        Assert.Equal("first", (await world.Send(request)).Answer?.Provider);
    }

    [Fact]
    public async Task Hanging_up_is_not_held_against_the_provider()
    {
        var world = new World();
        world.First.Answer = Scripted.Hangs;
        for (var i = 0; i < 5; i++) await HangUp(world);
        var first = world.Gateway.Status().Providers[0];
        Assert.Equal((BreakerState.Closed, 0, 5), (first.State, first.Failures, world.First.Calls));
    }

    [Fact]
    public async Task Hanging_up_during_the_trial_call_does_not_lock_the_provider_out()
    {
        var world = new World();
        world.First.Answer = Scripted.Fails(Failure.ServerError);
        for (var i = 0; i < 3; i++) await world.Send();
        world.Clock.Advance(TimeSpan.FromSeconds(30));
        world.First.Answer = Scripted.Hangs;
        await HangUp(world);
        world.First.Answer = Scripted.Works("back");
        Assert.Equal("back", (await world.Send()).Answer?.Text);
    }

    [Fact]
    public async Task When_every_provider_is_paused_the_refusal_says_when_the_first_trial_is()
    {
        var world = new World();
        world.First.Answer = Scripted.Fails(Failure.ServerError);
        for (var i = 0; i < 3; i++) await world.Send();
        world.Clock.Advance(TimeSpan.FromSeconds(10));
        world.Second.Answer = Scripted.Fails(Failure.ServerError);
        for (var i = 0; i < 3; i++) await world.Send();
        world.Clock.Advance(TimeSpan.FromSeconds(5));

        var result = await world.Send();
        Assert.Equal((Outcome.ProvidersUnavailable, 15.0), (result.Outcome, result.RetryAfterSeconds));
        Assert.Equal((3, 6), (world.First.Calls, world.Second.Calls));
        Assert.All(world.Last.Steps.Skip(3), step => Assert.Equal(StepKind.ProviderSkipped, step.Kind));
    }

    [Fact]
    public void A_route_to_an_unknown_provider_stops_the_start()
    {
        var route = new Route("fast", [new Target("nobody", "m", new Price(1, 1))]);
        var world = new World();
        Assert.Throws<ArgumentException>(() =>
            new ModelGateway([route], [world.First], world.Store, new GatewayOptions(), world.Clock));
    }

    private static async Task HangUp(World world)
    {
        using var stop = new CancellationTokenSource();
        var sending = world.Send(cancel: stop.Token);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sending);
    }
}
