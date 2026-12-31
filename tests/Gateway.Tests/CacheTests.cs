using Gateway.Core;
using Microsoft.Extensions.Time.Testing;

namespace Gateway.Tests;

public class CacheTests
{
    private static readonly Answer Saved = new("text", "p", "m", 1, 1, "complete");

    [Fact]
    public async Task The_same_request_is_answered_once_until_it_expires()
    {
        var world = new World();
        var request = World.Ask(cache: true);
        Assert.False((await world.Send(request)).FromCache);
        var again = await world.Send(request);
        Assert.True(again.FromCache);
        Assert.Equal(("from first", 0m, 1), (again.Answer!.Text, again.Cost, world.First.Calls));
        world.Clock.Advance(TimeSpan.FromMinutes(10));
        Assert.False((await world.Send(request)).FromCache);
    }

    [Fact]
    public async Task One_application_never_sees_the_answers_of_another()
    {
        var world = new World();
        var (_, otherKey) = world.Gateway.Apps.Add(World.Policy("Other"));
        var request = World.Ask(cache: true);
        await world.Send(request);
        Assert.False((await world.Gateway.Send(otherKey, request)).FromCache);
        Assert.Equal(2, world.First.Calls);
    }

    [Fact]
    public async Task Failures_and_refusals_are_not_saved()
    {
        var world = new World();
        var request = World.Ask(cache: true);
        world.First.Answer = Scripted.Fails(Failure.BadRequest);
        await world.Send(request);
        world.First.Answer = _ => Task.FromResult(new ProviderReply("", 1, 1, "declined"));
        Assert.Equal(Outcome.Answered, (await world.Send(request)).Outcome);
        world.First.Answer = Scripted.Works("good");
        var third = await world.Send(request);
        Assert.Equal(("good", false), (third.Answer!.Text, third.FromCache));
    }

    [Fact]
    public async Task A_request_can_ask_for_a_new_answer()
    {
        var world = new World();
        await world.Send(World.Ask(cache: true));
        Assert.False((await world.Send(World.Ask(cache: false))).FromCache);
    }

    [Fact]
    public void Every_part_of_the_request_matters()
    {
        var request = World.Ask("ab");
        ChatMessage user = new("user", "a"), reply = new("assistant", "b");
        string[] keys =
        [
            ResponseCache.KeyFor("app", request),
            ResponseCache.KeyFor("app2", request),
            ResponseCache.KeyFor("app", request with { Model = "other" }),
            ResponseCache.KeyFor("app", request with { MaxTokens = 7 }),
            ResponseCache.KeyFor("app", request with { System = "" }),
            ResponseCache.KeyFor("app", request with { System = "x" }),
            ResponseCache.KeyFor("app", request with { Messages = [user, reply] }),
            ResponseCache.KeyFor("app", request with { Messages = [new("user", "aassistantb")] }),
        ];
        Assert.Equal(keys.Length, keys.Distinct().Count());
        Assert.Equal(keys[0], ResponseCache.KeyFor("app", World.Ask("ab")));
    }

    [Fact]
    public void The_oldest_entry_leaves_when_it_is_full()
    {
        var clock = new FakeTimeProvider();
        var cache = new ResponseCache(TimeSpan.FromMinutes(1), 2, clock);
        foreach (var key in new[] { "a", "b", "c" })
        {
            cache.Save(key, Saved);
            clock.Advance(TimeSpan.FromSeconds(1));
        }
        Assert.Null(cache.Find("a"));
        Assert.NotNull(cache.Find("b"));
        Assert.NotNull(cache.Find("c"));
    }

    [Fact]
    public void An_answer_saved_again_is_not_removed_with_its_older_copy()
    {
        var clock = new FakeTimeProvider();
        var cache = new ResponseCache(TimeSpan.FromMinutes(1), 10, clock);
        cache.Save("a", Saved);
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Null(cache.Find("a"));

        // Saving clears out what has expired. The older copy of "a" goes, the new one must stay.
        cache.Save("a", Saved);
        cache.Save("b", Saved);
        Assert.NotNull(cache.Find("a"));
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Null(cache.Find("a"));
    }
}
