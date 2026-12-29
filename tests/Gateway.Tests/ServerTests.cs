using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Gateway.Core;
using Gateway.Server;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Gateway.Tests;

public sealed class ServerTests : IDisposable
{
    private const string Admin = "admin-key-for-tests";
    private const string Question = """{"model":"fast","messages":[{"role":"user","content":"hi"}],"maxTokens":100}""";
    private readonly string folder = Directory.CreateTempSubdirectory("gateway-tests-").FullName;
    private readonly WebApplicationFactory<Program> server;
    private readonly HttpClient client;

    public ServerTests()
    {
        server = Start(Admin);
        client = server.CreateClient();
    }

    [Fact]
    public async Task A_chat_request_gets_the_documented_reply()
    {
        var key = await AddApp();
        var (status, body) = await Call("POST", "/v1/chat", key, Question);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("Northgate", body.GetProperty("answeredBy").GetProperty("provider").GetString());
        Assert.Contains("simulated reply", body.GetProperty("text").GetString());
        Assert.InRange(body.GetProperty("usage").GetProperty("outputTokens").GetInt32(), 1, 100);
        Assert.True(body.GetProperty("cost").GetDecimal() > 0);
        Assert.True((await Call("POST", "/v1/chat", key, Question)).Body.GetProperty("fromCache").GetBoolean());
    }

    [Theory]
    [InlineData("not json", 400, "invalid_request")]
    [InlineData("null", 400, "invalid_request")]
    [InlineData("{}", 400, "invalid_request")]
    [InlineData("""{"model":"fast","messages":null}""", 400, "invalid_request")]
    [InlineData(
        """{"model":"fast","messages":[{"role":"user","content":"a"}],"max_tokens":9}""", 400, "invalid_request")]
    [InlineData("""{"model":"fast","messages":[]}""", 400, "invalid_request")]
    [InlineData("""{"model":"fast","messages":[null]}""", 400, "invalid_request")]
    [InlineData("""{"model":"nope","messages":[{"role":"user","content":"hi"}]}""", 403, "model_not_allowed")]
    public async Task Mistakes_are_explained_without_a_stack_trace(string body, int expected, string code)
    {
        var (status, answer) = await Call("POST", "/v1/chat", await AddApp(), body);
        Assert.Equal((expected, code), ((int)status, Code(answer)));
        Assert.DoesNotContain("Exception", answer.GetRawText());
        Assert.DoesNotContain("   at ", answer.GetRawText());
    }

    [Fact]
    public async Task Limits_have_their_own_status_codes()
    {
        Assert.Equal(401, (int)(await Call("POST", "/v1/chat", "wrong", Question)).Status);
        Assert.Equal(402, (int)(await Call("POST", "/v1/chat", await AddApp(budget: 0.0001m), Question)).Status);

        var key = await AddApp(burst: 1);
        await Call("POST", "/v1/chat", key, Question);
        using var refused = await client.SendAsync(Request("POST", "/v1/chat", key, Question));
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.InRange(refused.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, 60);
    }

    [Fact]
    public async Task A_broken_provider_can_be_simulated_and_is_replaced()
    {
        var broken = """{"delayMs":0,"fault":"ServerError","faultShare":1}""";
        Assert.Equal(204, (int)(await Call("PUT", "/admin/simulated/Northgate", Admin, broken)).Status);
        var (_, body) = await Call("POST", "/v1/chat", await AddApp(), Question);
        Assert.Equal("Harbour", body.GetProperty("answeredBy").GetProperty("provider").GetString());
        Assert.Equal(404, (int)(await Call("PUT", "/admin/simulated/nobody", Admin, broken)).Status);
        Assert.Equal(400, (int)(await Call("PUT", "/admin/simulated/Harbour", Admin, """{"delayMs":-5}""")).Status);
    }

    [Fact]
    public async Task The_admin_address_needs_the_admin_key()
    {
        var appKey = await AddApp();
        foreach (var key in new[] { null, "", "wrong", appKey })
        {
            Assert.Equal(401, (int)(await Call("GET", "/admin/status", key)).Status);
            Assert.Equal(401, (int)(await Call("POST", "/admin/apps", key, "{}")).Status);
        }
        var (status, body) = await Call("GET", "/admin/status", Admin);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.DoesNotContain(appKey, body.GetRawText());
        Assert.DoesNotContain(AppKey.Hash(appKey), body.GetRawText());
    }

    [Fact]
    public void Without_an_admin_key_nothing_opens_and_a_short_one_stops_the_start()
    {
        Assert.False(new AdminKey(null).Opens(""));
        Assert.False(new AdminKey("").Opens(""));
        Assert.Throws<InvalidOperationException>(() => new AdminKey("short"));
    }

    [Fact]
    public async Task Applications_can_be_added_and_removed()
    {
        var unknownModel = """{"name":"A","dailyBudget":1,"requestsPerMinute":60,"burst":5,"models":["nope"]}""";
        var noBudget = """{"name":"A","dailyBudget":0,"requestsPerMinute":60,"burst":5,"models":["fast"]}""";
        Assert.Equal(400, (int)(await Call("POST", "/admin/apps", Admin, unknownModel)).Status);
        Assert.Equal(400, (int)(await Call("POST", "/admin/apps", Admin, noBudget)).Status);

        var key = await AddApp();
        var status = (await Call("GET", "/admin/status", Admin)).Body;
        var id = status.GetProperty("apps")[0].GetProperty("id").GetString();
        Assert.Equal(204, (int)(await Call("DELETE", $"/admin/apps/{id}", Admin)).Status);
        Assert.Equal(404, (int)(await Call("DELETE", $"/admin/apps/{id}", Admin)).Status);
        Assert.Equal(401, (int)(await Call("POST", "/v1/chat", key, Question)).Status);
    }

    [Fact]
    public async Task The_Claude_settings_add_a_model_beside_the_simulated_ones()
    {
        server.Dispose();
        await using var withClaude = Start(Admin).WithWebHostBuilder(host => host.UseEnvironment("Claude"));
        using var response = await withClaude.CreateClient().SendAsync(Request("GET", "/admin/status", Admin, null));
        var status = await response.Content.ReadFromJsonAsync<JsonElement>();
        var models = status.GetProperty("routes").EnumerateArray()
            .Select(route => route.GetProperty("name").GetString());
        Assert.Equal(["careful", "claude", "fast"], models.Order());
        var claude = status.GetProperty("providers").EnumerateArray()
            .Single(provider => provider.GetProperty("name").GetString() == AnthropicProvider.ProviderName);
        Assert.Equal(JsonValueKind.Null, claude.GetProperty("simulated").ValueKind);
    }

    [Fact]
    public async Task A_page_on_another_host_name_is_turned_away()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Host = "evil.example";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(request)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }

    public void Dispose()
    {
        server.Dispose();
        Directory.Delete(folder, recursive: true);
    }

    private WebApplicationFactory<Program> Start(string adminKey) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseSetting("Gateway:Database", Path.Combine(folder, "gateway.db"));
            host.UseSetting("Gateway:SimulatedProviders:Northgate:DelayMs", "0");
            host.UseSetting("Gateway:SimulatedProviders:Harbour:DelayMs", "0");
            host.UseSetting(AdminKey.Variable, adminKey);
        });

    private async Task<string> AddApp(decimal budget = 1, int burst = 20)
    {
        var policy = new AppPolicy("Shop", budget, RequestsPerMinute: 1, burst, ["fast"]);
        var body = JsonSerializer.Serialize(policy, GatewayJson.Default.AppPolicy);
        var (status, answer) = await Call("POST", "/admin/apps", Admin, body);
        Assert.Equal(HttpStatusCode.Created, status);
        return answer.GetProperty("key").GetString()!;
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> Call(
        string method, string path, string? key, string? body = null)
    {
        using var response = await client.SendAsync(Request(method, path, key, body));
        var hasBody = response.StatusCode != HttpStatusCode.NoContent;
        return (response.StatusCode, hasBody ? await response.Content.ReadFromJsonAsync<JsonElement>() : default);
    }

    private static HttpRequestMessage Request(string method, string path, string? key, string? body)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (key is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        if (body is not null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return request;
    }

    private static string? Code(JsonElement body) => body.GetProperty("error").GetProperty("code").GetString();
}
