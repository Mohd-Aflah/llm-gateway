using Gateway.Core;
using Microsoft.Extensions.Time.Testing;

namespace Gateway.Tests;

public class BreakerTests
{
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(10);
    private readonly FakeTimeProvider clock = new();
    private readonly CircuitBreaker breaker;

    public BreakerTests() => breaker = new CircuitBreaker(2, Pause, clock);

    [Fact]
    public void Only_failures_in_a_row_open_it()
    {
        Call(false);
        Call(true);
        Call(false);
        Assert.Equal(BreakerState.Closed, breaker.Read().State);
        Call(false);
        Assert.Equal((BreakerState.Open, 2, Pause), breaker.Read());
        Assert.Null(breaker.TryEnter());
    }

    [Fact]
    public void After_the_pause_exactly_one_trial_is_allowed()
    {
        Open();
        clock.Advance(Pause);
        var entered = new CircuitBreaker.Permit?[16];
        Parallel.For(0, entered.Length, i => entered[i] = breaker.TryEnter());
        var trial = Assert.Single(entered, permit => permit is not null);
        trial!.Report(worked: false);
        Assert.Null(breaker.TryEnter());
        clock.Advance(Pause);
        Call(true);
        Assert.Equal(BreakerState.Closed, breaker.Read().State);
    }

    [Fact]
    public void A_trial_that_never_ran_is_handed_back()
    {
        Open();
        clock.Advance(Pause);
        breaker.TryEnter()!.Dispose();
        Assert.NotNull(breaker.TryEnter());
    }

    [Fact]
    public void A_late_result_from_before_the_pause_is_ignored()
    {
        var slow = breaker.TryEnter()!;
        Open();
        slow.Report(worked: true);
        Assert.Equal(BreakerState.Open, breaker.Read().State);
    }

    private void Open()
    {
        Call(false);
        Call(false);
    }

    private void Call(bool worked) => breaker.TryEnter()!.Report(worked);
}
