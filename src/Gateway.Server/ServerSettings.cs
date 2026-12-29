// The settings file, as types. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

using Gateway.Core;

namespace Gateway.Server;

public sealed record ServerSettings
{
    /// <summary>The SQLite file. Like the dashboard, it is found from the folder with the settings file.</summary>
    public string Database { get; init; } = "gateway.db";

    /// <summary>The built dashboard. The server runs without it when the folder does not exist.</summary>
    public string Dashboard { get; init; } = "../../web/dist";

    public GatewayOptions Options { get; init; } = new();
    public Dictionary<string, SimulatedSettings> SimulatedProviders { get; init; } = [];

    /// <summary>Each public model name with the provider models to try, in order.</summary>
    public Dictionary<string, List<Target>> Models { get; init; } = [];

    public bool UsesClaude =>
        Models.Values.Any(targets => targets.Any(t => t.Provider == AnthropicProvider.ProviderName));
}
