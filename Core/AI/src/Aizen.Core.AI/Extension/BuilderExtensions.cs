using Aizen.Core.AI.Abstraction.Knowledge;
using Aizen.Core.AI.Abstraction.Privacy;
using Aizen.Core.AI.Abstraction.Prompts;
using Aizen.Core.AI.Abstraction.Retrieval;
using Aizen.Core.AI.Abstraction.Settings;
using Aizen.Core.AI.Abstraction.Usage;
using Aizen.Core.AI.Evaluation;
using Aizen.Core.AI.Knowledge;
using Aizen.Core.AI.Privacy;
using Aizen.Core.AI.Prompts;
using Aizen.Core.AI.Retrieval;
using Aizen.Core.AI.Usage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aizen.Core.AI.Extension;

public static class BuilderExtensions
{
    /// <summary>
    /// Registers chunking, ingestion, hybrid retrieval, prompts, redaction, cost and budget services bound to the
    /// <c>AizenAI</c> section. The host must also register an <see cref="IKnowledgeIndex"/>
    /// (<see cref="AddAizenAIInMemoryKnowledgeIndex"/> or the pgvector package) and an
    /// <c>IAizenEmbeddingService</c> (the gateway package).
    /// </summary>
    public static IServiceCollection AddAizenAI(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<AizenAiOptions>().Bind(configuration.GetSection(AizenAiOptions.SectionName));
        services.TryAddSingleton(TimeProvider.System);

        services.TryAddSingleton<ITextChunker, MarkdownTextChunker>();
        services.TryAddSingleton<ISensitiveDataRedactor, RegexSensitiveDataRedactor>();
        services.TryAddSingleton<IPromptCatalog, InMemoryPromptCatalog>();
        services.TryAddSingleton<IAiCostCalculator, AiCostCalculator>();
        services.TryAddSingleton<IAiSpendStore, InMemoryAiSpendStore>();
        services.TryAddSingleton<IAiBudgetGuard, AiBudgetGuard>();
        services.TryAddSingleton<IAiInvocationRecorder, LoggingAiInvocationRecorder>();

        services.TryAddScoped<IKnowledgeIngestionService, KnowledgeIngestionService>();
        services.TryAddScoped<IKnowledgeRetriever, HybridKnowledgeRetriever>();
        services.TryAddSingleton<RetrievalEvaluator>();
        return services;
    }

    /// <summary>Adds a versioned prompt to the catalog. Call once per version.</summary>
    public static IServiceCollection AddAizenAIPrompt(this IServiceCollection services, PromptTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return services.AddSingleton(template);
    }

    /// <summary>Process-local index for tests and local development only.</summary>
    public static IServiceCollection AddAizenAIInMemoryKnowledgeIndex(this IServiceCollection services)
    {
        services.TryAddSingleton<IKnowledgeIndex, InMemoryKnowledgeIndex>();
        return services;
    }
}
