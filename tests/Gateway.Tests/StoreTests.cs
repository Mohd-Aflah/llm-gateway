using Gateway.Core;
using Gateway.Server;

namespace Gateway.Tests;

public sealed class StoreTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("gateway-tests-").FullName;

    private string Database => Path.Combine(folder, "gateway.db");

    [Fact]
    public async Task Applications_spending_and_usage_survive_a_restart()
    {
        string key;
        using (var store = new SqliteStore(Database))
        {
            var before = new World(store: store);
            key = before.Key;
            await before.Send();
        }
        using var reopened = new SqliteStore(Database);
        var after = new World(store: reopened);
        var app = after.Gateway.Status().Apps.Single(a => a.Id != after.App.Id);
        Assert.Equal(World.RealCost, app.Spent);
        Assert.Equal(["fast"], app.Policy.Models);
        Assert.Equal(World.RealCost, after.Last.Cost);
        Assert.Equal(Outcome.Answered, (await after.Gateway.Send(key, World.Ask())).Outcome);
    }

    [Fact]
    public void A_crash_during_a_call_counts_the_worst_case()
    {
        var day = new DateOnly(2026, 5, 1);
        using (var store = new SqliteStore(Database))
        {
            store.SettleCharge(store.OpenCharge("a", day, 0.5m), 0.1000001m);
            store.OpenCharge("a", day, 0.25m);
            store.OpenCharge("a", day.AddDays(-1), 9);
            store.OpenCharge("b", day, 1);
        }
        using var reopened = new SqliteStore(Database);
        var charges = reopened.ChargesOn(day);
        Assert.Equal((0.3500001m, 1m), (charges["a"], charges["b"]));
    }

    [Fact]
    public void A_second_gateway_cannot_share_the_file()
    {
        var store = new SqliteStore(Database);
        Assert.Throws<InvalidOperationException>(() => new SqliteStore(Database));
        store.Dispose();
        new SqliteStore(Database).Dispose();
    }

    [Fact]
    public void Odd_text_is_stored_as_text()
    {
        using var store = new SqliteStore(Database);
        var app = new StoredApp("x'); DROP TABLE apps; --", "hash", World.Policy("O'Brien \"Ltd\""));
        store.SaveApp(app);
        Assert.Equal("O'Brien \"Ltd\"", Assert.Single(store.LoadApps()).Policy.Name);
        store.RemoveApp(app.Id);
        Assert.Empty(store.LoadApps());
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);
}
