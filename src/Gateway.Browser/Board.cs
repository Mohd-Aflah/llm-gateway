// Runs the real gateway inside a web page, with simulated providers. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using Gateway.Core;

namespace Gateway.Browser;

[SupportedOSPlatform("browser")]
public static partial class Board
{
    private static readonly GatewayOptions Options = new()
    {
        FailuresToOpen = 3,
        BreakerPause = TimeSpan.FromSeconds(15),
        CacheLifetime = TimeSpan.FromMinutes(5),
    };

    private static readonly Route[] Routes =
    [
        new("fast",
        [
            new("Northgate", "wren-small", new(1, 5), TimeoutMs: 2_500),
            new("Harbour", "tern-small", new(1.5m, 6), TimeoutMs: 2_500),
            new("Millbrook", "heron-small", new(2, 8), TimeoutMs: 2_500),
        ]),
        new("careful",
        [
            new("Harbour", "tern-large", new(4, 20), TimeoutMs: 2_500),
            new("Millbrook", "heron-large", new(5, 25), TimeoutMs: 2_500),
        ]),
    ];

    private static readonly AppPolicy[] Policies =
    [
        new("Shop assistant", DailyBudget: 0.05m, RequestsPerMinute: 60, Burst: 40, ["fast", "careful"]),
        new("Weekly reports", DailyBudget: 2, RequestsPerMinute: 12, Burst: 4, ["careful"]),
    ];

    private static readonly Dictionary<string, string> Keys = [];
    private static SimulatedProvider[] providers = [];
    private static ModelGateway gateway = Build();

    public static void Main()
    {
    }

    [JSExport]
    internal static void Reset() => gateway = Build();

    [JSExport]
    internal static string Status() => JsonSerializer.Serialize(gateway.Status(), GatewayJson.Default.GatewayStatus);

    [JSExport]
    internal static async Task<string> Send(string appId, string request)
    {
        var chat = JsonSerializer.Deserialize(request, GatewayJson.Default.ChatRequest)!;
        var result = await gateway.Send(Keys.GetValueOrDefault(appId), chat);
        return JsonSerializer.Serialize(result, GatewayJson.Default.GatewayResult);
    }

    [JSExport]
    internal static void Simulate(string provider, string settings)
    {
        var next = JsonSerializer.Deserialize(settings, GatewayJson.Default.SimulatedSettings)!;
        if (next.Problem() is { } problem) throw new ArgumentException(problem);
        providers.Single(p => p.Name == provider).Settings = next;
    }

    private static ModelGateway Build()
    {
        var time = TimeProvider.System;
        providers =
        [
            new("Northgate", new(DelayMs: 700), time, Random.Shared),
            new("Harbour", new(DelayMs: 1_000), time, Random.Shared),
            new("Millbrook", new(DelayMs: 1_300), time, Random.Shared),
        ];
        var built = new ModelGateway(Routes, providers, new MemoryStore(), Options, time);
        Keys.Clear();
        foreach (var policy in Policies)
        {
            var (app, key) = built.Apps.Add(policy);
            Keys[app.Id] = key;
        }
        return built;
    }
}
