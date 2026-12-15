using Aizen.Modules.MarineIntelligence.Application.Approval;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Application.Tools;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Aizen.Modules.MarineIntelligence.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddMarineIntelligenceApplicationServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // CQRS handlers and validators are discovered by the starter.

        // marine-intelligence/03 — Tool Gateway. Scoped: ToolGateway holds the per-request unit of work, and
        // ToolRegistry's only dependency (the IAgentTool set) is scoped too, so there is no captive-dependency
        // risk from mixing lifetimes here.
        services.AddScoped<IAgentTool, GetVesselContextTool>();
        // marine-intelligence/05 — registered as an ordinary IAgentTool too: ToolRegistry's hard level filter
        // (not this registration) is what keeps it out of the model-facing set; TryGetApprovedTool is the only
        // path that can ever resolve it.
        services.AddScoped<IAgentTool, CreateServiceRequestTool>();
        services.AddScoped<ToolRegistry>();
        services.AddScoped<ToolGateway>();

        services.AddOptions<ApprovalOptions>().Bind(configuration.GetSection(ApprovalOptions.SectionName));
        services.AddScoped<ApprovalExpirySweep>();

        // marine-intelligence/04 — Singleton: the category catalog's whole point is an across-requests TTL
        // cache; its only dependency (the RemoteCall client) is Transient, so there is no captive-dependency
        // risk holding it from a Singleton.
        services.AddSingleton<IServiceCategoryCatalog, ServiceCategoryCatalog>();

        services.AddOptions<AssessmentOptions>().Bind(configuration.GetSection(AssessmentOptions.SectionName));
        services.AddOptions<SafetyOptions>().Bind(configuration.GetSection(SafetyOptions.SectionName));
        services.AddSingleton<ISafetyPolicy, SafetyPolicy>();

        // Singleton: the queue's whole point is to outlive any single request/scope. Registered under its
        // concrete type too so the host's AssessmentRunnerService can reach the ChannelReader directly.
        services.AddSingleton<AssessmentRunQueue>();
        services.AddSingleton<IAssessmentRunQueue>(sp => sp.GetRequiredService<AssessmentRunQueue>());

        // Scoped: shares the ToolGateway/unit-of-work scope the rest of one assessment step uses.
        services.AddScoped<IAssessmentOutputValidator, AssessmentOutputValidator>();
        services.AddScoped<AssessmentExecutor>();

        return services;
    }
}
