using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;

namespace Aizen.Core.AI.Abstraction.Providers;

/// <summary>
/// One chat provider a host module can register (core-ai/02). Core/AI itself references neither this interface's
/// implementations nor any vendor SDK — only a host that calls e.g. <c>AddAizenAIAnthropicProvider()</c> pulls
/// that provider's package in.
/// </summary>
public interface IAizenChatProvider
{
    /// <summary>Lower-case, stable, e.g. "anthropic". Matched case-insensitively against
    /// <c>AizenAI:Gateway:Chat:Provider</c>.</summary>
    string Name { get; }

    /// <summary>Builds the provider's <see cref="IChatClient"/>. Throws <see cref="InvalidOperationException"/>
    /// with a clear message on bad configuration (missing key, invalid endpoint, etc.) — never a silent fallback
    /// or a network call made just to validate.</summary>
    IChatClient Create(AizenChatProviderContext context);
}

/// <summary>
/// Everything a provider needs to build its client. <paramref name="ProviderSection"/> is
/// <c>AizenAI:Providers:{ProviderName}</c> — the provider reads its own keys from it (e.g. <c>ApiKey</c>,
/// <c>Endpoint</c>) without needing to know the full configuration path.
/// </summary>
public sealed record AizenChatProviderContext(string ModelId, IConfiguration ProviderSection, IServiceProvider Services);
