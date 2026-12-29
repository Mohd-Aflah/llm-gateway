// Claude models through Anthropic's official C# SDK. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using Gateway.Core;

namespace Gateway.Server;

/// <summary>
/// The client must not retry by itself: the gateway decides about the next attempt, and each one needs its own
/// money set aside.
/// </summary>
public sealed class AnthropicProvider(IAnthropicClient client) : IProvider
{
    public const string ProviderName = "anthropic";

    public string Name => ProviderName;

    public async Task<ProviderReply> Ask(string model, ChatRequest request, CancellationToken cancel)
    {
        try
        {
            return Read(await client.Messages.Create(Translate(model, request), cancel));
        }
        catch (AnthropicApiException error)
        {
            var status = (int)error.StatusCode;
            throw new ProviderException(ProviderException.FromStatus(status), $"Error {status}", error);
        }
        catch (AnthropicIOException error)
        {
            var failure = NeverConnected(error) ? Failure.Unreachable : Failure.NoAnswer;
            throw new ProviderException(failure, "The connection failed", error);
        }
    }

    private static MessageCreateParams Translate(string model, ChatRequest request) => new()
    {
        Model = model,
        // Thinking counts towards this limit, so it also limits the cost.
        MaxTokens = request.MaxTokens,
        System = request.System is { } text ? new MessageCreateParamsSystem(text) : null,
        OutputConfig = new OutputConfig { Effort = Effort.Low },
        Messages =
        [
            .. request.Messages.Select<ChatMessage, MessageParam>(message => message.Role == "user"
                ? new UserMessageParam { Content = message.Content }
                : new AssistantMessageParam { Content = message.Content }),
        ],
    };

    private static ProviderReply Read(Message message)
    {
        var usage = message.Usage;
        var read = usage.InputTokens + (usage.CacheCreationInputTokens ?? 0) + (usage.CacheReadInputTokens ?? 0);
        var text = string.Concat(message.Content.Select(block => block.Value).OfType<TextBlock>().Select(b => b.Text));
        var finish = message.StopReason?.Raw() switch
        {
            "refusal" => "declined",
            "max_tokens" => "length",
            _ => "complete",
        };
        return new ProviderReply(text, read, usage.OutputTokens, finish);
    }

    private static bool NeverConnected(Exception error) =>
        error.InnerException is HttpRequestException
        {
            HttpRequestError: HttpRequestError.NameResolutionError
                or HttpRequestError.ConnectionError
                or HttpRequestError.SecureConnectionError,
        };
}
