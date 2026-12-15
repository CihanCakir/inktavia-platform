using Anthropic;
using Aizen.Core.AI.Abstraction.Providers;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace Aizen.Core.AI.Providers.Anthropic;

/// <summary>Anthropic chat provider (core-ai/02), registered under the name "anthropic".</summary>
public sealed class AnthropicChatProvider : IAizenChatProvider
{
    private const int DefaultMaxOutputTokens = 1024;

    public string Name => "anthropic";

    public IChatClient Create(AizenChatProviderContext context)
    {
        var apiKey = context.ProviderSection["ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException(
                "AizenAI:Gateway:Chat:Provider is \"anthropic\" but AizenAI:Providers:Anthropic:ApiKey is not " +
                "set. Provide it via configuration/secret, or switch AizenAI:Gateway:Chat:Provider back to \"none\".");

        var maxOutputTokens = DefaultMaxOutputTokens;
        var rawMaxOutputTokens = context.ProviderSection["MaxOutputTokens"];
        if (!string.IsNullOrWhiteSpace(rawMaxOutputTokens) && !int.TryParse(rawMaxOutputTokens, out maxOutputTokens))
            throw new InvalidOperationException(
                $"AizenAI:Providers:Anthropic:MaxOutputTokens \"{rawMaxOutputTokens}\" is not an integer.");

        var client = new AnthropicClient { ApiKey = apiKey };
        return client.AsIChatClient(context.ModelId, maxOutputTokens);
    }
}

public static class BuilderExtensions
{
    /// <summary>Registers the Anthropic chat provider so the registry (<c>AddAizenAIChatClient()</c>) can select
    /// it by name. Does not itself choose the active provider — <c>AizenAI:Gateway:Chat:Provider</c> does.</summary>
    public static IServiceCollection AddAizenAIAnthropicProvider(this IServiceCollection services)
        => services.AddSingleton<IAizenChatProvider, AnthropicChatProvider>();
}
