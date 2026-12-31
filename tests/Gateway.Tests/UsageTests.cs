using System.Text.Json;
using Gateway.Core;

namespace Gateway.Tests;

public class UsageTests
{
    private const string Secret = "my secret question";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_people_wrote_is_kept_only_when_asked(bool keep)
    {
        var world = new World(options: new GatewayOptions { KeepPrompts = keep });
        await world.Send(World.Ask(Secret));
        var record = JsonSerializer.Serialize(world.Last, GatewayJson.Default.UsageRecord);
        Assert.Equal(keep, record.Contains(Secret));
        Assert.DoesNotContain("from first", record);
    }

    [Fact]
    public async Task A_record_says_who_answered_and_what_it_cost()
    {
        var world = new World();
        await world.Send();
        var record = world.Last;
        Assert.Equal(("Shop", "fast"), (record.App, record.Model));
        Assert.Equal(("first", "first-model"), (record.Provider, record.ProviderModel));
        Assert.Equal((1_000, 1_000, World.RealCost), (record.InputTokens, record.OutputTokens, record.Cost));
        Assert.Equal(StepKind.KeyAccepted, record.Steps[0].Kind);
        Assert.Equal(StepKind.ProviderAnswered, record.Steps[^1].Kind);
    }

    [Fact]
    public async Task A_refusal_is_recorded_with_its_reason_but_an_unknown_key_is_not()
    {
        var world = new World(burst: 1);
        await world.Send();
        await world.Send();
        var record = world.Last;
        Assert.Equal((Outcome.RateLimited, StepKind.RateRefused), (record.Outcome, record.Steps[^1].Kind));
        Assert.Contains("Too many requests", record.Message);

        await world.Gateway.Send("gw_unknown", World.Ask());
        Assert.Equal(2, world.Gateway.Status().Recent.Count);
    }

    [Fact]
    public async Task A_running_request_can_be_watched()
    {
        var world = new World();
        var answer = new TaskCompletionSource<ProviderReply>();
        world.First.Answer = _ => answer.Task;
        var sending = world.Send();
        Assert.Equal(StepKind.ProviderCalled, Assert.Single(world.Gateway.Status().Running).Steps[^1].Kind);
        answer.SetResult(new ProviderReply("ok", 1, 1, "complete"));
        await sending;
        Assert.Empty(world.Gateway.Status().Running);
    }

    [Fact]
    public async Task The_simulated_provider_follows_its_settings()
    {
        var world = new World();
        var provider = new SimulatedProvider("sim", new(DelayMs: 200), world.Clock, new Random(1));
        var request = World.Ask(maxTokens: 50);
        var asking = provider.Ask("m", request, default);
        Assert.False(asking.IsCompleted);
        world.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Assert.InRange((await asking).OutputTokens, 1, 50);

        provider.Settings = new(0, SimulatedFault.RateLimited);
        var problem = await Assert.ThrowsAsync<ProviderException>(() => provider.Ask("m", request, default));
        Assert.Equal(Failure.RateLimited, problem.Failure);

        provider.Settings = new(0, SimulatedFault.ServerError, FaultShare: 0.3);
        var failed = 0;
        for (var i = 0; i < 1_000; i++)
            failed += await provider.Ask("m", request, default).ContinueWith(call => call.IsFaulted ? 1 : 0);
        Assert.InRange(failed, 250, 350);
        Assert.NotNull(new SimulatedSettings(FaultShare: 1.1).Problem());
        Assert.NotNull(new SimulatedSettings(DelayMs: -1).Problem());
    }
}
