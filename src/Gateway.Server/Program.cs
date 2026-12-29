// Starts the gateway. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

using Anthropic;
using Gateway.Core;
using Gateway.Server;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Extensions.FileProviders;

const int LargestBody = 1_000_000;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(server => server.Limits.MaxRequestBodySize = LargestBody);

var services = builder.Services;
services.AddSingleton(TimeProvider.System);
services.AddSingleton(provider =>
    provider.GetRequiredService<IConfiguration>().GetSection("Gateway").Get<ServerSettings>() ?? new());
services.AddSingleton(provider =>
    new AdminKey(provider.GetRequiredService<IConfiguration>()[AdminKey.Variable]));
services.AddSingleton<IGatewayStore>(provider =>
    new SqliteStore(FullPath(provider.GetRequiredService<ServerSettings>().Database)));
services.AddSingleton<IReadOnlyList<IProvider>>(provider =>
{
    var settings = provider.GetRequiredService<ServerSettings>();
    var time = provider.GetRequiredService<TimeProvider>();
    var providers = settings.SimulatedProviders
        .Select(entry => new SimulatedProvider(entry.Key, entry.Value, time, Random.Shared))
        .ToList<IProvider>();
    if (settings.UsesClaude) providers.Add(new AnthropicProvider(new AnthropicClient { MaxRetries = 0 }));
    return providers;
});
services.AddSingleton(provider =>
{
    var settings = provider.GetRequiredService<ServerSettings>();
    return new ModelGateway(
        settings.Models.Select(entry => new Gateway.Core.Route(entry.Key, entry.Value)),
        provider.GetRequiredService<IReadOnlyList<IProvider>>(),
        provider.GetRequiredService<IGatewayStore>(),
        settings.Options,
        provider.GetRequiredService<TimeProvider>());
});

var app = builder.Build();

// Built now rather than on the first request, so a mistake in the settings stops the start.
app.Services.GetRequiredService<AdminKey>();
app.Services.GetRequiredService<ModelGateway>();

app.UseExceptionHandler(failed => failed.Run(async context =>
{
    var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    if (error is OperationCanceledException && context.RequestAborted.IsCancellationRequested) return;
    await Endpoints.Error(500, "internal_error", "The gateway had a problem. Its log says more.").ExecuteAsync(context);
}));
app.Use((context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.XFrameOptions = "DENY";
    return next(context);
});

var dashboard = FullPath(app.Services.GetRequiredService<ServerSettings>().Dashboard);
if (Directory.Exists(dashboard))
    app.UseFileServer(new FileServerOptions { FileProvider = new PhysicalFileProvider(dashboard) });

app.MapGateway();
await app.RunAsync();

string FullPath(string path) => Path.GetFullPath(path, builder.Environment.ContentRootPath);
