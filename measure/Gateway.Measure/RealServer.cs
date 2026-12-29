// The real server on a real port, with stand-in providers. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

using System.Net.Http.Headers;
using System.Net.Http.Json;
using Gateway.Core;
using Gateway.Server;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Gateway.Measure;

public sealed class RealServer : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("gateway-measure-").FullName;
    private readonly WebApplicationFactory<SqliteStore> factory;
    private readonly HttpClient http;

    public RealServer(params IProvider[] providers)
    {
        factory = new WebApplicationFactory<SqliteStore>().WithWebHostBuilder(host =>
        {
            host.UseContentRoot(folder);
            host.ConfigureLogging(logging => logging.ClearProviders());
            host.ConfigureTestServices(services =>
            {
                services.AddSingleton<IReadOnlyList<IProvider>>(providers);
                services.AddSingleton(new ServerSettings
                {
                    Database = Path.Combine(folder, "gateway.db"),
                    // The breaker must not end a burst early, because this is about the budget.
                    Options = new GatewayOptions { FailuresToOpen = 1_000 },
                    Models = new()
                    {
                        ["test"] = [.. providers.Select(p => new Target(p.Name, "stand-in", StandIn.Price, 300))],
                    },
                });
            });
        });
        factory.UseKestrel(0);
        factory.StartServer();
        http = new HttpClient { BaseAddress = factory.ClientOptions.BaseAddress };
    }

    public ModelGateway Gateway => factory.Services.GetRequiredService<ModelGateway>();

    public (string Id, string Key) AddApp(decimal budget)
    {
        var (app, key) = Gateway.Apps.Add(new AppPolicy("Measure", budget, 100_000, 100_000, ["test"]));
        return (app.Id, key);
    }

    /// <summary>Returns the HTTP status.</summary>
    public async Task<int> Send(string key, ChatRequest request)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, "/v1/chat")
        {
            Content = JsonContent.Create(request, GatewayJson.Default.ChatRequest),
            Headers = { Authorization = new AuthenticationHeaderValue("Bearer", key) },
        };
        using var response = await http.SendAsync(message);
        await response.Content.ReadAsByteArrayAsync();
        return (int)response.StatusCode;
    }

    public void Dispose()
    {
        http.Dispose();
        factory.Dispose();
        Directory.Delete(folder, recursive: true);
    }
}
