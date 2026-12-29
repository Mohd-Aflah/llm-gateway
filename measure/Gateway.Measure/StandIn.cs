// A provider on its own HTTP port that keeps its own bill. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using Gateway.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Gateway.Measure;

public sealed record Call(string Bill, int InputTokens, int MaxTokens);

public sealed record CallReply(string Text, int InputTokens, int OutputTokens);

public sealed class StandIn : IAsyncDisposable
{
    public static readonly Price Price = new(4, 20);

    /// <summary>Longer than the gateway waits, so the caller gives up on a call that is still billed.</summary>
    private static readonly TimeSpan Hang = TimeSpan.FromMilliseconds(600);

    private readonly ConcurrentDictionary<string, decimal> bills = new();
    private readonly WebApplication app;

    private StandIn(WebApplication app) => this.app = app;

    public Uri Address => new(app.Urls.First());

    public decimal BillFor(string name) => bills.GetValueOrDefault(name);

    public static async Task<StandIn> Start()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var standIn = new StandIn(builder.Build());
        standIn.app.MapPost("/instant", (Call call) => new CallReply("ok", call.InputTokens, 10));
        standIn.app.MapPost("/uneven", standIn.Uneven);
        await standIn.app.StartAsync();
        return standIn;
    }

    public ValueTask DisposeAsync() => app.DisposeAsync();

    /// <summary>One call in ten fails unbilled, one in twenty is billed but never answers in time.</summary>
    private async Task<IResult> Uneven(Call call)
    {
        var luck = Random.Shared.NextDouble();
        await Task.Delay(Random.Shared.Next(0, 20));
        if (luck < 0.10) return Results.StatusCode(500);
        var output = Random.Shared.Next(1, call.MaxTokens + 1);
        bills.AddOrUpdate(
            call.Bill,
            _ => Price.Of(call.InputTokens, output),
            (_, sum) => sum + Price.Of(call.InputTokens, output));
        if (luck < 0.15) await Task.Delay(Hang);
        return Results.Ok(new CallReply("ok", call.InputTokens, output));
    }
}

/// <summary>How the gateway, and the comparison without it, reach the stand-in.</summary>
public sealed class StandInProvider(string name, HttpClient http, string path) : IProvider
{
    public string Name => name;

    public async Task<ProviderReply> Ask(string model, ChatRequest request, CancellationToken cancel)
    {
        var bill = request.Messages[0].Content;
        using var response = await http.PostAsJsonAsync(path, new Call(bill, bill.Length, request.MaxTokens), cancel);
        if (response.StatusCode != HttpStatusCode.OK)
            throw new ProviderException(ProviderException.FromStatus((int)response.StatusCode), "Refused");
        var reply = await response.Content.ReadFromJsonAsync<CallReply>(cancel);
        return new ProviderReply(reply!.Text, reply.InputTokens, reply.OutputTokens, "complete");
    }
}
