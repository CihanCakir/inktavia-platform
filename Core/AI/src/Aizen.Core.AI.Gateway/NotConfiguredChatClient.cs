using Aizen.Core.AI.Abstraction.Providers;
using Microsoft.Extensions.AI;

namespace Aizen.Core.AI.Gateway;

/// <summary>
/// The default <see cref="IChatClient"/> when <c>AizenAI:Gateway:Chat:Provider</c> is <c>none</c> (or unset). The
/// host starts and runs normally; any attempt to actually call a model fails fast with a clear error instead of
/// a silent no-op or an accidental network call.
/// </summary>
public sealed class NotConfiguredChatClient : IChatClient
{
    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        => throw new AiProviderNotConfiguredException(
            "No AI provider is configured. Set AizenAI:Gateway:Chat:Provider to \"anthropic\" and provide " +
            "AizenAI:Providers:Anthropic:ApiKey to enable model calls.");

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        => throw new AiProviderNotConfiguredException(
            "No AI provider is configured. Set AizenAI:Gateway:Chat:Provider to \"anthropic\" and provide " +
            "AizenAI:Providers:Anthropic:ApiKey to enable model calls.");

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
