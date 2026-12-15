using Aizen.Core.AI.Abstraction.Knowledge;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Aizen.Core.AI.Postgres.Extension;

public static class BuilderExtensions
{
    /// <summary>
    /// Uses pgvector as the knowledge index, configured from <c>AizenAI:PgVector</c>. Uses its own data source so
    /// the knowledge database can live apart from the module databases.
    /// </summary>
    public static IServiceCollection AddAizenAIPgVectorKnowledgeIndex(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<PgVectorOptions>()
            .Bind(configuration.GetSection(PgVectorOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.ConnectionString), "AizenAI:PgVector:ConnectionString is required.")
            .ValidateOnStart();

        services.TryAddKeyedSingleton<NpgsqlDataSource>(nameof(PgVectorKnowledgeIndex),
            (sp, _) => NpgsqlDataSource.Create(sp.GetRequiredService<IOptions<PgVectorOptions>>().Value.ConnectionString));
        services.TryAddSingleton<IKnowledgeIndex>(sp => new PgVectorKnowledgeIndex(
            sp.GetRequiredKeyedService<NpgsqlDataSource>(nameof(PgVectorKnowledgeIndex)),
            sp.GetRequiredService<IOptions<PgVectorOptions>>()));
        return services;
    }
}
