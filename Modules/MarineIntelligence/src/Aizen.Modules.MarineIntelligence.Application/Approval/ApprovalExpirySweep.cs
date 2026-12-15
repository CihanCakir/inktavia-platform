using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.MarineIntelligence.Application.Approval;

/// <summary>
/// mi/05 decisions 1, 3, 11: expires an <c>AwaitingApproval</c> run whose window has passed, and an
/// <see cref="Domain.Entities.Approval.ApprovalGrantEntity"/> whose own TTL has passed — pure status
/// transitions, no lease or executor needed for either. Split out of
/// <c>AssessmentRecoverySweepService</c> so each half is independently unit-testable against an in-memory
/// <see cref="MarineIntelligenceDbContext"/>.
/// </summary>
public sealed class ApprovalExpirySweep
{
    private const int BatchSize = 50;

    private readonly MarineIntelligenceDbContext _db;

    public ApprovalExpirySweep(MarineIntelligenceDbContext db)
    {
        _db = db;
    }

    /// <summary>Returns how many approval windows were expired.</summary>
    public async Task<int> ExpireApprovalWindowsAsync(DateTime utcNow, CancellationToken ct)
    {
        var expired = await _db.AgentRuns
            .Where(x => !x.IsDeleted && x.Status == AgentRunStatus.AwaitingApproval && x.ApprovalExpiresAt <= utcNow)
            .Take(BatchSize)
            .ToListAsync(ct);

        foreach (var run in expired) run.ExpireApproval(utcNow);
        if (expired.Count > 0) await _db.SaveChangesAsync(ct);
        return expired.Count;
    }

    /// <summary>Returns how many grants were expired.</summary>
    public async Task<int> ExpireGrantsAsync(DateTime utcNow, CancellationToken ct)
    {
        var expired = await _db.ApprovalGrants
            .Where(x => !x.IsDeleted && x.Status == ApprovalGrantStatus.Active && x.ExpiresAtUtc <= utcNow)
            .Take(BatchSize)
            .ToListAsync(ct);

        foreach (var grant in expired) grant.Expire();
        if (expired.Count > 0) await _db.SaveChangesAsync(ct);
        return expired.Count;
    }
}
