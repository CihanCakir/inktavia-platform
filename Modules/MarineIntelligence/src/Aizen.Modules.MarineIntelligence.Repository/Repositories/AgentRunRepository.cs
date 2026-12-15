using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using Aizen.Modules.MarineIntelligence.Domain.Interface.Repository;
using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.MarineIntelligence.Repository.Repositories;

[DocumentationInfo("Agent run repository", "EF Core implementation of IAgentRunRepository.")]
public sealed class AgentRunRepository : IAgentRunRepository
{
    private const int MaxPageSize = 100;

    private readonly MarineIntelligenceDbContext _db;

    public AgentRunRepository(MarineIntelligenceDbContext db) => _db = db;

    public Task<AgentRunEntity?> GetForOwnerAsync(long runId, long ownerUserId, CancellationToken ct = default)
    {
        // An unauthenticated request has user id 0; it must never match a row.
        if (ownerUserId <= 0) return Task.FromResult<AgentRunEntity?>(null);

        return WithSteps()
            .FirstOrDefaultAsync(x => x.Id == runId && x.OwnerUserId == ownerUserId && !x.IsDeleted, ct);
    }

    public async Task<IReadOnlyList<AgentRunEntity>> ListForOwnerAsync(
        long ownerUserId, int skip, int take, CancellationToken ct = default)
    {
        if (ownerUserId <= 0) return Array.Empty<AgentRunEntity>();

        return await _db.AgentRuns
            .AsNoTracking()
            .Where(x => x.OwnerUserId == ownerUserId && !x.IsDeleted)
            .OrderByDescending(x => x.Id)
            .Skip(Math.Max(skip, 0))
            .Take(Math.Clamp(take, 1, MaxPageSize))
            .ToListAsync(ct);
    }

    public Task<AgentRunEntity?> GetForExecutionAsync(long runId, CancellationToken ct = default)
        => WithSteps().FirstOrDefaultAsync(x => x.Id == runId && !x.IsDeleted, ct);

    public async Task<IReadOnlyList<long>> GetRecoverableIdsAsync(DateTime utcNow, int take, CancellationToken ct = default)
        => await _db.AgentRuns
            .AsNoTracking()
            .Where(x => !x.IsDeleted
                && (x.Status == AgentRunStatus.Created
                    || x.Status == AgentRunStatus.Running
                    || x.Status == AgentRunStatus.Executing
                    || x.Status == AgentRunStatus.OutcomeUnknown)
                && (x.LeaseExpiresAt == null || x.LeaseExpiresAt <= utcNow))
            .OrderBy(x => x.Id)
            .Take(Math.Clamp(take, 1, MaxPageSize))
            .Select(x => x.Id)
            .ToListAsync(ct);

    public async Task AddAsync(AgentRunEntity run, CancellationToken ct = default)
        => await _db.AgentRuns.AddAsync(run, ct);

    private IQueryable<AgentRunEntity> WithSteps()
        => _db.AgentRuns.Include(x => x.Steps).ThenInclude(x => x.ToolInvocation);
}
