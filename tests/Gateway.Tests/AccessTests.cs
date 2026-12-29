using Gateway.Core;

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
}
