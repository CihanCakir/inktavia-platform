using Aizen.Core.AI.Abstraction.Usage;
using Aizen.Modules.MarineIntelligence.Domain.Interface.Repository;
using Aizen.Modules.MarineIntelligence.Repository.Repositories;
using Aizen.Modules.MarineIntelligence.Repository.Usage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aizen.Modules.MarineIntelligence.Repository;

public static class DependencyInjection
{
    public static IServiceCollection AddMarineIntelligenceRepository(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddScoped<IAgentRunRepository, AgentRunRepository>();

        // Replaces the log-only recorder of Aizen.Core.AI in either registration order: AddAizenAI uses TryAdd.
        services.Replace(ServiceDescriptor.Singleton<IAiInvocationRecorder, PersistentAiInvocationRecorder>());

        return services;
    }
}
