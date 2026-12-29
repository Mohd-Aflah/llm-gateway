using System.Net;
using System.Text;
using System.Text.Json;
using Anthropic;
using Gateway.Core;
using Gateway.Server;

namespace Gateway.Tests;

/// <summary>The official SDK runs for real here, but a stand-in answers instead of Anthropic.</summary>
public class AnthropicTests
{
    private sealed class StandIn(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancel)
        {
            Requests.Add(await request.Content!.ReadAsStringAsync(cancel));
            return answer();
        }
    }

    private static readonly ChatRequest Request = new(
        "claude", [new("user", "a"), new("assistant", "b"), new("user", "c")], System: "Be brief", MaxTokens: 500);

    [Fact]
    public async Task The_request_and_the_reply_are_translated()
    {
        var standIn = new StandIn(() => Json(200, Message("end_turn")));
        var reply = await Provider(standIn).Ask("claude-opus-5-6", Request, default);
        Assert.Equal(new ProviderReply("Hello there", 30, 7, "complete"), reply);

        var sent = JsonDocument.Parse(Assert.Single(standIn.Requests)).RootElement;
        Assert.Equal("claude-opus-5-6", sent.GetProperty("model").GetString());
        Assert.Equal(500, sent.GetProperty("max_tokens").GetInt32());
        Assert.Equal("Be brief", sent.GetProperty("system").GetString());
        var roles = sent.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("role").GetString());
        Assert.Equal(["user", "assistant", "user"], roles);
    }

    [Theory]
    [InlineData("refusal", "declined")]
    [InlineData("max_tokens", "length")]
    public async Task Other_endings_are_named(string reason, string finish)
    {
        var standIn = new StandIn(() => Json(200, Message(reason)));
        Assert.Equal(finish, (await Provider(standIn).Ask("claude-opus-5-6", Request, default)).Finish);
    }

    [Theory]
    [InlineData(400, Failure.BadRequest)]
    [InlineData(401, Failure.Misconfigured)]
    [InlineData(429, Failure.RateLimited)]
    [InlineData(529, Failure.ServerError)]
    public async Task Errors_are_sorted_and_never_retried_here(int status, Failure expected)
    {
        var standIn = new StandIn(() => Json(
            status, """{"type":"error","error":{"type":"api_error","message":"no"},"request_id":"r"}"""));
        var problem = await Assert.ThrowsAsync<ProviderException>(() =>
            Provider(standIn).Ask("claude-opus-5-6", Request, default));
        Assert.Equal(expected, problem.Failure);
        Assert.Single(standIn.Requests);
    }

    [Theory]
    [InlineData(HttpRequestError.ConnectionError, Failure.Unreachable)]
    [InlineData(HttpRequestError.ResponseEnded, Failure.NoAnswer)]
    public async Task A_lost_connection_may_cost_money_but_a_failed_one_does_not(
        HttpRequestError error, Failure expected)
    {
        var standIn = new StandIn(() => throw new HttpRequestException(error));
        var problem = await Assert.ThrowsAsync<ProviderException>(() =>
            Provider(standIn).Ask("claude-opus-5-6", Request, default));
        Assert.Equal(expected, problem.Failure);
    }

    private static AnthropicProvider Provider(StandIn standIn) => new(new AnthropicClient
    {
        ApiKey = "stand-in",
        MaxRetries = 0,
        HttpClient = new HttpClient(standIn),
    });

    private static HttpResponseMessage Json(int status, string body) =>
        new((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static string Message(string reason) => $$"""
        {
          "id": "msg_1", "type": "message", "role": "assistant", "model": "claude-opus-5-6",
          "content": [
            { "type": "thinking", "thinking": "", "signature": "s" },
            { "type": "text", "text": "Hello " },
            { "type": "text", "text": "there" }
          ],
          "stop_reason": "{{reason}}", "stop_sequence": null,
          "usage": {
            "input_tokens": 25, "output_tokens": 7, "cache_creation_input_tokens": 3, "cache_read_input_tokens": 2
          }
        }
        """;
}
