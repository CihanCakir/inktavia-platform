using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;

namespace Aizen.Modules.MarineIntelligence.Domain.Interface.Repository;

/// <summary>
/// Data access for agent runs. Anything done for a user goes through the owner-scoped methods; the others are for
/// the module's own background execution only.
/// </summary>
[DocumentationInfo("Agent run repository interface", "Data access contract for the agent run aggregate.")]
public interface IAgentRunRepository
{
    /// <summary>The run with its steps, only if it belongs to <paramref name="ownerUserId"/>.</summary>
    Task<AgentRunEntity?> GetForOwnerAsync(long runId, long ownerUserId, CancellationToken ct = default);

    /// <summary>The owner's runs, newest first, without steps.</summary>
    Task<IReadOnlyList<AgentRunEntity>> ListForOwnerAsync(long ownerUserId, int skip, int take, CancellationToken ct = default);

    /// <summary>The run with its steps, for background execution. Not for user requests.</summary>
    Task<AgentRunEntity?> GetForExecutionAsync(long runId, CancellationToken ct = default);

    /// <summary>Ids of runs that still need an executor: never started, or working without an active lease.</summary>
    Task<IReadOnlyList<long>> GetRecoverableIdsAsync(DateTime utcNow, int take, CancellationToken ct = default);

    Task AddAsync(AgentRunEntity run, CancellationToken ct = default);
}
