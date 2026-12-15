using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using Aizen.Modules.MarineIntelligence.Domain.Interface.Repository;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;

/// <summary>In-memory stand-in: ToolGateway only ever calls <see cref="GetForExecutionAsync"/>.</summary>
public sealed class FakeAgentRunRepository : IAgentRunRepository
{
    private readonly Dictionary<long, AgentRunEntity> _runs = new();

    public void Add(long runId, AgentRunEntity run) => _runs[runId] = run;

    public Task<AgentRunEntity?> GetForExecutionAsync(long runId, CancellationToken ct = default)
        => Task.FromResult(_runs.TryGetValue(runId, out var run) ? run : null);

    public Task<AgentRunEntity?> GetForOwnerAsync(long runId, long ownerUserId, CancellationToken ct = default)
        => throw new NotSupportedException("Not used by ToolGateway.");

    public Task<IReadOnlyList<AgentRunEntity>> ListForOwnerAsync(long ownerUserId, int skip, int take, CancellationToken ct = default)
        => throw new NotSupportedException("Not used by ToolGateway.");

    public Task<IReadOnlyList<long>> GetRecoverableIdsAsync(DateTime utcNow, int take, CancellationToken ct = default)
        => throw new NotSupportedException("Not used by ToolGateway.");

    public Task AddAsync(AgentRunEntity run, CancellationToken ct = default)
        => throw new NotSupportedException("Not used by ToolGateway.");
}
