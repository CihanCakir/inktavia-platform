using Aizen.Core.AI.Abstraction.Embeddings;
using Aizen.Core.AI.Abstraction.Privacy;
using Aizen.Core.AI.Abstraction.Providers;
using Aizen.Core.AI.Abstraction.Usage;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Aizen.Core.AI.Gateway.Extension;

public static class BuilderExtensions
{
    private const string NoneProvider = "none";

    /// <summary>Binds <c>AizenAI:Gateway</c>. Call after <c>AddAizenAI</c>.</summary>
    public static IServiceCollection AddAizenAIGateway(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<GatewayOptions>().Bind(configuration.GetSection(GatewayOptions.SectionName));
        return services;
    }

    /// <summary>
    /// Registers <see cref="IChatClient"/> as the provider client wrapped by the gateway. The provider client
    /// comes from the host, for example the Anthropic SDK's or OllamaSharp's IChatClient.
    /// </summary>
    public static IServiceCollection AddAizenAIChatClient(
        this IServiceCollection services, Func<IServiceProvider, IChatClient> providerClient)
    {
        ArgumentNullException.ThrowIfNull(providerClient);
        return services.AddSingleton<IChatClient>(sp => new AizenGatewayChatClient(
            providerClient(sp),
            sp.GetRequiredService<IOptions<GatewayOptions>>().Value.Chat,
            sp.GetRequiredService<ISensitiveDataRedactor>(),
            sp.GetRequiredService<IAiInvocationRecorder>(),
            sp.GetRequiredService<IAiCostCalculator>(),
            sp.GetRequiredService<IAiBudgetGuard>(),
            sp.GetRequiredService<TimeProvider>()));
    }

    /// <summary>
    /// Registers <see cref="IChatClient"/> by selecting an <see cref="IAizenChatProvider"/> registered in code
    /// (core-ai/02) by name, from <c>AizenAI:Gateway:Chat:Provider</c> — no assembly or type names in
    /// configuration, no reflection loading. <c>none</c>/empty resolves to <see cref="NotConfiguredChatClient"/>
    /// without the host needing to register any provider package at all.
    /// </summary>
    public static IServiceCollection AddAizenAIChatClient(this IServiceCollection services)
        => AddAizenAIChatClient(services, BuildProviderClient);

    private static IChatClient BuildProviderClient(IServiceProvider sp)
    {
        var configuration = sp.GetRequiredService<IConfiguration>();
        var chatOptions = sp.GetRequiredService<IOptions<GatewayOptions>>().Value.Chat;
        var provider = chatOptions.Provider;

        if (string.IsNullOrWhiteSpace(provider) || provider.Equals(NoneProvider, StringComparison.OrdinalIgnoreCase))
            return new NotConfiguredChatClient();

        var modelId = chatOptions.ModelId;
        if (string.IsNullOrWhiteSpace(modelId) || modelId.Equals(NoneProvider, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"AizenAI:Gateway:Chat:Provider is \"{provider}\" but AizenAI:Gateway:Chat:ModelId is not set " +
                "(or is still the \"none\" placeholder — that value is reserved and never a real model id).");

        var registered = sp.GetServices<IAizenChatProvider>().ToList();
        var match = registered.FirstOrDefault(p => string.Equals(p.Name, provider, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            var allowed = new[] { NoneProvider }.Concat(registered.Select(p => p.Name));
            throw new InvalidOperationException(
                $"Unknown AizenAI:Gateway:Chat:Provider \"{provider}\". Allowed values: " +
                $"{string.Join(", ", allowed.Select(name => $"\"{name}\""))}.");
        }

        var providerSection = configuration.GetSection($"AizenAI:Providers:{match.Name}");
        return match.Create(new AizenChatProviderContext(modelId, providerSection, sp));
    }

    /// <summary>Registers <see cref="IAizenEmbeddingService"/> over the host's embedding generator.</summary>
    public static IServiceCollection AddAizenAIEmbeddings(
        this IServiceCollection services, Func<IServiceProvider, IEmbeddingGenerator<string, Embedding<float>>> providerGenerator)
    {
        ArgumentNullException.ThrowIfNull(providerGenerator);
        return services.AddSingleton<IAizenEmbeddingService>(sp => new ExtensionsAiEmbeddingService(
            providerGenerator(sp),
            sp.GetRequiredService<IOptions<GatewayOptions>>().Value.Embedding,
            sp.GetRequiredService<IAiInvocationRecorder>(),
            sp.GetRequiredService<IAiCostCalculator>(),
            sp.GetRequiredService<IAiBudgetGuard>(),
            sp.GetRequiredService<TimeProvider>()));
    }
}
