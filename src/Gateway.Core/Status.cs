// What the dashboard shows. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

using System.Text.Json.Serialization;

namespace Gateway.Core;

public sealed record AppStatus(string Id, AppPolicy Policy, decimal Spent, decimal Reserved, double RequestsLeft);

/// <param name="RetryInSeconds">How long until a paused provider gets a trial call.</param>
/// <param name="Simulated">The settings of a simulated provider. Empty for a real one.</param>
public sealed record ProviderStatus(
    string Name, BreakerState State, int Failures, double RetryInSeconds, SimulatedSettings? Simulated);

public sealed record RunningRequest(string Id, string App, string Model, IReadOnlyList<Step> Steps);

public sealed record GatewayStatus(
    DateOnly Day,
    IReadOnlyList<AppStatus> Apps,
    IReadOnlyList<Route> Routes,
    IReadOnlyList<ProviderStatus> Providers,
    IReadOnlyList<RunningRequest> Running,
    IReadOnlyList<UsageRecord> Recent);

public sealed record NewApp(string Id, string Key);

/// <summary>One JSON format for the server, the store and the browser. Unknown or missing fields are errors.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(ChatRequest))]
[JsonSerializable(typeof(GatewayResult))]
[JsonSerializable(typeof(GatewayStatus))]
[JsonSerializable(typeof(AppPolicy))]
[JsonSerializable(typeof(NewApp))]
[JsonSerializable(typeof(SimulatedSettings))]
[JsonSerializable(typeof(UsageRecord))]
public sealed partial class GatewayJson : JsonSerializerContext;
