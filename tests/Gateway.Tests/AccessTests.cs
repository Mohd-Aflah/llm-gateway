using Gateway.Core;
using Microsoft.Extensions.Time.Testing;

namespace Gateway.Tests;

public class AccessTests
{
    [Fact]
    public async Task Unknown_keys_and_models_are_refused()
    {
        var world = new World();
        Assert.Equal(Outcome.UnknownKey, (await world.Gateway.Send(null, World.Ask())).Outcome);
        Assert.Equal(Outcome.UnknownKey, (await world.Gateway.Send(world.Key + "x", World.Ask())).Outcome);
        var hash = world.Store.LoadApps()[0].KeyHash;
        Assert.Equal(Outcome.UnknownKey, (await world.Gateway.Send(hash, World.Ask())).Outcome);
        Assert.Equal(Outcome.ModelNotAllowed, (await world.Send(World.Ask() with { Model = "other" })).Outcome);
        Assert.Equal(Outcome.ModelNotAllowed, (await world.Send(World.Ask() with { Model = "missing" })).Outcome);
        Assert.Equal(0, world.First.Calls + world.Second.Calls);
    }

    [Fact]
    public async Task A_removed_application_is_shut_out()
    {
        var world = new World();
        Assert.True(world.Gateway.Apps.Remove(world.App.Id));
        Assert.False(world.Gateway.Apps.Remove(world.App.Id));
        Assert.Equal(Outcome.UnknownKey, (await world.Send()).Outcome);
        Assert.Empty(world.Store.LoadApps());
    }

    [Fact]
    public void Only_the_hash_of_a_key_is_stored()
    {
        var key = AppKey.From(new byte[32]);
        Assert.Equal("gw_AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", key);
        Assert.Throws<ArgumentException>(() => AppKey.From(new byte[31]));
        var world = new World();
        var stored = Assert.Single(world.Store.LoadApps());
        Assert.Equal(AppKey.Hash(world.Key), stored.KeyHash);
        Assert.DoesNotContain(world.Key[3..], stored.ToString());
    }

    [Fact]
    public async Task The_bucket_allows_a_burst_then_refills_steadily()
    {
        var world = new World(burst: 2);
        await world.Send();
        await world.Send();
        var refused = await world.Send();
        Assert.Equal((Outcome.RateLimited, 1.0), (refused.Outcome, refused.RetryAfterSeconds!.Value));
        world.Clock.Advance(TimeSpan.FromMilliseconds(999));
        Assert.Equal(Outcome.RateLimited, (await world.Send()).Outcome);
        world.Clock.Advance(TimeSpan.FromMilliseconds(2));
        Assert.Equal(Outcome.Answered, (await world.Send()).Outcome);
        world.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(2, world.Status.RequestsLeft);
    }

    [Fact]
    public void A_refused_request_does_not_use_up_the_refill()
    {
        var clock = new FakeTimeProvider();
        var bucket = new TokenBucket(1, perSecond: 0.5, clock);
        Assert.True(bucket.TryTake(out _));
        Assert.False(bucket.TryTake(out var wait));
        Assert.Equal(TimeSpan.FromSeconds(2), wait);
        clock.Advance(TimeSpan.FromSeconds(1.5));
        Assert.False(bucket.TryTake(out wait));
        Assert.Equal(TimeSpan.FromSeconds(0.5), wait);
        clock.Advance(TimeSpan.FromSeconds(0.5));
        Assert.True(bucket.TryTake(out _));
        Assert.False(bucket.TryTake(out _));
    }

    [Fact]
    public void An_application_needs_a_name_a_budget_limits_and_a_model()
    {
        var good = World.Policy("Shop");
        var largest = good with
        {
            Name = new string('a', 60),
            DailyBudget = 1_000_000,
            RequestsPerMinute = 100_000,
            Burst = 100_000,
        };
        Assert.Null(largest.Problem());
        Assert.Null((good with { DailyBudget = 0.000001m, RequestsPerMinute = 1, Burst = 1 }).Problem());

        Assert.Contains("name", (good with { Name = " " }).Problem());
        Assert.Contains("name", (good with { Name = new string('a', 61) }).Problem());
        Assert.Contains("budget", (good with { DailyBudget = 0 }).Problem());
        Assert.Contains("budget", (good with { DailyBudget = -1 }).Problem());
        Assert.Contains("budget", (good with { DailyBudget = 1_000_000.01m }).Problem());
        Assert.Contains("a minute", (good with { RequestsPerMinute = 0 }).Problem());
        Assert.Contains("a minute", (good with { RequestsPerMinute = 100_001 }).Problem());
        Assert.Contains("burst", (good with { Burst = 0 }).Problem());
        Assert.Contains("burst", (good with { Burst = 100_001 }).Problem());
        Assert.Contains("one model", (good with { Models = [] }).Problem());
    }

    [Theory]
    [InlineData("", "hi", 10, "which model")]
    [InlineData("fast", " ", 10, "some content")]
    [InlineData("fast", "hi", 0, "maxTokens")]
    [InlineData("fast", "hi", 16_001, "maxTokens")]
    public void Bad_requests_are_explained(string model, string text, int maxTokens, string expected) =>
        Assert.Contains(expected, new ChatRequest(model, [new("user", text)], MaxTokens: maxTokens).Problem());

    [Fact]
    public void Message_order_and_size_are_checked()
    {
        Assert.Contains("between 1 and", new ChatRequest("fast", []).Problem());
        Assert.Contains("come from the user", new ChatRequest("fast", [new("assistant", "hi")]).Problem());
        Assert.Contains("user or assistant", new ChatRequest("fast", [new("system", "hi")]).Problem());
        Assert.Contains("longer than", new ChatRequest("fast", [new("user", new string('a', 200_001))]).Problem());
        Assert.Null(new ChatRequest("fast", [new("user", "a"), new("assistant", "b"), new("user", "c")]).Problem());
    }

    [Fact]
    public void Requests_at_the_limits_are_accepted()
    {
        ChatMessage user = new("user", "a");
        Assert.Null(new ChatRequest("fast", [user], MaxTokens: 1).Problem());
        Assert.Null(new ChatRequest("fast", [user], MaxTokens: 16_000).Problem());
        Assert.Null(new ChatRequest("fast", [.. Enumerable.Repeat(user, 100)]).Problem());
        Assert.Contains("between 1 and", new ChatRequest("fast", [.. Enumerable.Repeat(user, 101)]).Problem());
        Assert.Null(new ChatRequest("fast", [new("user", new string('a', 200_000))]).Problem());
        // The system text counts towards the length too.
        var withSystem = new ChatRequest("fast", [new("user", new string('a', 199_999))], System: "ab");
        Assert.Contains("longer than", withSystem.Problem());
    }
}
