// The HTTP addresses. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Gateway.Core;

namespace Gateway.Server;

public static class Endpoints
{
    public static void MapGateway(this WebApplication app)
    {
        app.MapGet("/health", () => Results.Json(new { status = "ready" }));
        app.MapPost("/v1/chat", Chat);

        var admin = app.MapGroup("/admin").AddEndpointFilter(async (context, next) =>
            context.HttpContext.RequestServices.GetRequiredService<AdminKey>().Opens(Bearer(context.HttpContext))
                ? await next(context)
                : Error(401, "unknown_key", $"The admin key is missing or wrong. It is set with {AdminKey.Variable}."));
        admin.MapGet("/status", (ModelGateway gateway) =>
            Results.Json(gateway.Status(), GatewayJson.Default.GatewayStatus));
        admin.MapPost("/apps", AddApp);
        admin.MapDelete("/apps/{id}", (string id, ModelGateway gateway) =>
            gateway.Apps.Remove(id) ? Results.NoContent() : Error(404, "not_found", "There is no such application."));
        admin.MapPut("/simulated/{name}", ChangeSimulation);
    }

    public static IResult Error(int status, string code, string message, string? id = null) =>
        Results.Json(new { id, error = new { code, message } }, statusCode: status);

    private static async Task<IResult> Chat(HttpContext context, ModelGateway gateway)
    {
        var (request, problem) = await Read(context, GatewayJson.Default.ChatRequest);
        if (request is null) return problem!;

        var result = await gateway.Send(Bearer(context), request, context.RequestAborted);
        if (result.Answer is { } answer)
        {
            return Results.Json(new
            {
                id = result.Id,
                model = request.Model,
                text = answer.Text,
                finish = answer.Finish,
                answeredBy = new { provider = answer.Provider, model = answer.ProviderModel },
                usage = new { inputTokens = answer.InputTokens, outputTokens = answer.OutputTokens },
                cost = result.Cost,
                fromCache = result.FromCache,
            });
        }
        if (result.RetryAfterSeconds is { } wait)
        {
            var seconds = Math.Max(1, (int)Math.Ceiling(wait));
            context.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        }
        var code = JsonNamingPolicy.SnakeCaseLower.ConvertName(result.Outcome.ToString());
        return Error(StatusOf(result.Outcome), code, result.Message, result.Id == "" ? null : result.Id);
    }

    private static int StatusOf(Outcome outcome) => outcome switch
    {
        Outcome.InvalidRequest => 400,
        Outcome.UnknownKey => 401,
        Outcome.BudgetExhausted => 402,
        Outcome.ModelNotAllowed => 403,
        Outcome.RejectedByProvider => 422,
        Outcome.RateLimited => 429,
        _ => 503,
    };

    private static async Task<IResult> AddApp(HttpContext context, ModelGateway gateway)
    {
        var (policy, problem) = await Read(context, GatewayJson.Default.AppPolicy);
        if (policy is null) return problem!;
        if (policy.Problem() is { } mistake) return Error(400, "invalid_request", mistake);
        if (policy.Models.Except(gateway.Models).FirstOrDefault() is { } unknown)
            return Error(400, "invalid_request", $"There is no model called \"{unknown}\".");
        var (app, key) = gateway.Apps.Add(policy);
        return Results.Json(new NewApp(app.Id, key), GatewayJson.Default.NewApp, statusCode: 201);
    }

    private static async Task<IResult> ChangeSimulation(
        string name, HttpContext context, IReadOnlyList<IProvider> providers)
    {
        if (providers.OfType<SimulatedProvider>().FirstOrDefault(p => p.Name == name) is not { } provider)
            return Error(404, "not_found", "There is no simulated provider with this name.");
        var (settings, problem) = await Read(context, GatewayJson.Default.SimulatedSettings);
        if (settings is null) return problem!;
        if (settings.Problem() is { } mistake) return Error(400, "invalid_request", mistake);
        provider.Settings = settings;
        return Results.NoContent();
    }

    private static async Task<(T? Value, IResult? Problem)> Read<T>(HttpContext context, JsonTypeInfo<T> type)
        where T : class
    {
        try
        {
            var value = await JsonSerializer.DeserializeAsync(context.Request.Body, type, context.RequestAborted);
            return value is null ? (null, Error(400, "invalid_request", "The body is empty.")) : (value, null);
        }
        catch (JsonException mistake)
        {
            var place = mistake.Path is { Length: > 1 } path ? $" Look at {path}." : "";
            return (null, Error(400, "invalid_request", $"The body is not in the expected JSON format.{place}"));
        }
        catch (BadHttpRequestException mistake)
        {
            return (null, Error(mistake.StatusCode, "invalid_request", "The body could not be read or is too large."));
        }
    }

    private static string? Bearer(HttpContext context)
    {
        const string scheme = "Bearer ";
        var header = context.Request.Headers.Authorization.ToString();
        return header.StartsWith(scheme, StringComparison.OrdinalIgnoreCase) ? header[scheme.Length..].Trim() : null;
    }
}
