using Aizen.Core.AI.Abstraction.Providers;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OllamaSharp;
using OllamaSharp.Models;

namespace Aizen.Core.AI.Providers.Ollama;

/// <summary>Local Ollama chat provider (core-ai/02), registered under the name "ollama".</summary>
public sealed class OllamaChatProvider : IAizenChatProvider
{
    private const string DefaultEndpoint = "http://localhost:11434";

    public string Name => "ollama";

    public IChatClient Create(AizenChatProviderContext context)
    {
        var endpointRaw = context.ProviderSection["Endpoint"];
        if (string.IsNullOrWhiteSpace(endpointRaw)) endpointRaw = DefaultEndpoint;
        if (!Uri.TryCreate(endpointRaw, UriKind.Absolute, out var endpoint) ||
            (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException(
                $"AizenAI:Providers:Ollama:Endpoint \"{endpointRaw}\" is not an absolute http(s) URI.");

        var disableThinking = true;
        var rawDisableThinking = context.ProviderSection["DisableThinking"];
        if (!string.IsNullOrWhiteSpace(rawDisableThinking) && !bool.TryParse(rawDisableThinking, out disableThinking))
            throw new InvalidOperationException(
                $"AizenAI:Providers:Ollama:DisableThinking \"{rawDisableThinking}\" is not a boolean.");

        // OllamaApiClient's default constructor builds its own HttpClient with the .NET default 100 s Timeout.
        // That competes with AizenGatewayChatClient's own CancelAfter(_options.Timeout): whichever fires first
        // wins, so a configured Gateway.Chat.Timeout above 100 s is silently capped at 100 s, and even a shorter
        // configured timeout can be misreported as outcome "Cancelled" instead of "TimedOut" if HttpClient's
        // internal token (not the gateway's) happens to be the one that fired. Giving HttpClient an infinite
        // timeout makes the gateway's own cancellation the only one that can ever fire — confirmed: a linked
        // CancellationTokenSource.CancelAfter does abort a hung OllamaApiClient call promptly (verified against a
        // never-responding HttpMessageHandler), so no Core/AI gateway change is needed.
        var httpClient = new HttpClient { BaseAddress = endpoint, Timeout = Timeout.InfiniteTimeSpan };
        var ollamaClient = new OllamaApiClient(httpClient, context.ModelId);

        // Qwen3 and other reasoning models emit "thinking" text by default; most callers need the final answer
        // only, never the reasoning trace.
        return disableThinking ? new OllamaThinkingDisabledChatClient(ollamaClient) : ollamaClient;
    }
}

/// <summary>
/// Forces <c>think: false</c> on every call to the inner Ollama client (see OllamaSharp's
/// <see cref="OllamaOption.Think"/>), so a reasoning model's "thinking" text never reaches the response.
/// </summary>
internal sealed class OllamaThinkingDisabledChatClient : DelegatingChatClient
{
    public OllamaThinkingDisabledChatClient(IChatClient innerClient) : base(innerClient)
    {
    }

    public override Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        => base.GetResponseAsync(messages, WithThinkingDisabled(options), cancellationToken);

    public override IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        => base.GetStreamingResponseAsync(messages, WithThinkingDisabled(options), cancellationToken);

    private static ChatOptions WithThinkingDisabled(ChatOptions? options)
    {
        var result = options?.Clone() ?? new ChatOptions();
        result.AddOllamaOption(OllamaOption.Think, false);
        return result;
    }
}

public static class BuilderExtensions
{
    /// <summary>Registers the Ollama chat provider so the registry (<c>AddAizenAIChatClient()</c>) can select it
    /// by name. Does not itself choose the active provider — <c>AizenAI:Gateway:Chat:Provider</c> does.</summary>
    public static IServiceCollection AddAizenAIOllamaProvider(this IServiceCollection services)
        => services.AddSingleton<IAizenChatProvider, OllamaChatProvider>();
}
