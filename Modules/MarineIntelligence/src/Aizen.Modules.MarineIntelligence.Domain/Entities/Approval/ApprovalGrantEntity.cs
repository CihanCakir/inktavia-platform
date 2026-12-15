using Aizen.Core.Domain;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;

namespace Aizen.Modules.MarineIntelligence.Domain.Entities.Approval;

/// <summary>
/// One-time, short-lived authorization for the agent to run exactly one side-effecting tool call
/// (marine-intelligence/05, decision 3). Created when the owner approves a proposal; consumed in the same
/// transaction as <c>AgentRunEntity.BeginApprovedAction</c>. At most one <see cref="ApprovalGrantStatus.Active"/>
/// grant per run (unique filtered index, enforced by the database — see
/// <c>ApprovalGrantEntityConfiguration</c>). <see cref="Outcome"/> is set once the approved action's real result
/// is known (immediately, or later by reconciliation); a <see cref="ApprovalGrantOutcome.Failed"/> grant does not
/// lock the proposal for editing — only an <see cref="ApprovalGrantStatus.Active"/> grant, or a
/// <see cref="ApprovalGrantStatus.Consumed"/> one that is still unresolved or succeeded, does.
/// </summary>
[DocumentationInfo("Approval grant entity", "One-time, short-lived authorization to run one approved side-effecting tool call for a run.")]
[NoMessagebusSync]
public sealed class ApprovalGrantEntity : AizenEntityWithAudit
{
    private ApprovalGrantEntity() { }

    public long RunId { get; private set; }
    public long OwnerUserId { get; private set; }
    public string ToolName { get; private set; } = default!;
    public string ToolVersion { get; private set; } = default!;
    public AgentActionLevel ActionLevel { get; private set; }

    /// <summary>Canonical-JSON SHA-256 of the create payload built from the stored proposal + run, computed at
    /// grant time and re-checked at execution time — a tampered proposal after the grant was created is
    /// <c>grant-mismatch</c>, never executed.</summary>
    public string ArgumentsHash { get; private set; } = default!;

    /// <summary>Carried to the SR create call as its idempotency key. A retry (same grant, reconciliation) reuses
    /// this key; a new approval after a failed/expired/revoked grant always gets a brand new one.</summary>
    public Guid IdempotencyKey { get; private set; }

    /// <summary>The <c>AssessmentEntity.ProposalVersion</c> the owner approved — must match at consumption time.</summary>
    public int ProposalVersion { get; private set; }

    public DateTime GrantedAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime? ConsumedAtUtc { get; private set; }
    public ApprovalGrantStatus Status { get; private set; }
    public ApprovalGrantOutcome? Outcome { get; private set; }

    public static ApprovalGrantEntity Create(
        long runId, long ownerUserId, string toolName, string toolVersion, AgentActionLevel actionLevel,
        string argumentsHash, int proposalVersion, DateTime utcNow, TimeSpan ttl)
    {
        if (runId <= 0) throw new ArgumentOutOfRangeException(nameof(runId));
        if (ownerUserId <= 0) throw new ArgumentOutOfRangeException(nameof(ownerUserId));
        ArgumentException.ThrowIfNullOrWhiteSpace(toolName);
        ArgumentException.ThrowIfNullOrWhiteSpace(toolVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(argumentsHash);
        if (proposalVersion <= 0) throw new ArgumentOutOfRangeException(nameof(proposalVersion));
        if (ttl <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(ttl));

        return new ApprovalGrantEntity
        {
            RunId = runId,
            OwnerUserId = ownerUserId,
            ToolName = toolName,
            ToolVersion = toolVersion,
            ActionLevel = actionLevel,
            ArgumentsHash = argumentsHash,
            IdempotencyKey = Guid.NewGuid(),
            ProposalVersion = proposalVersion,
            GrantedAtUtc = utcNow,
            ExpiresAtUtc = utcNow + ttl,
            Status = ApprovalGrantStatus.Active,
            IsActive = true,
        };
    }

    /// <summary>True while <see cref="Status"/> is <see cref="ApprovalGrantStatus.Active"/> and locks the
    /// proposal; a <see cref="ApprovalGrantStatus.Consumed"/> grant still locks until its outcome is known to be
    /// a failure (<see cref="ApprovalGrantOutcome.Failed"/> unlocks it).</summary>
    public bool LocksProposal =>
        Status == ApprovalGrantStatus.Active ||
        (Status == ApprovalGrantStatus.Consumed && Outcome != ApprovalGrantOutcome.Failed);

    public bool IsExpired(DateTime utcNow) => Status == ApprovalGrantStatus.Active && utcNow >= ExpiresAtUtc;

    /// <summary>Consumed in the same transaction as <c>AgentRunEntity.BeginApprovedAction</c> — the caller saves
    /// both in one <c>SaveChanges</c>.</summary>
    public void Consume(DateTime utcNow)
    {
        if (Status != ApprovalGrantStatus.Active)
            throw new InvalidOperationException($"Only an Active grant can be consumed (was {Status}).");
        if (utcNow >= ExpiresAtUtc)
            throw new InvalidOperationException("This grant has expired and cannot be consumed.");

        Status = ApprovalGrantStatus.Consumed;
        ConsumedAtUtc = utcNow;
    }

    /// <summary>Records the real-world result once it is known (immediately, or later by reconciliation).
    /// Idempotent in effect but asserts: a grant's outcome is set exactly once.</summary>
    public void SetOutcome(bool succeeded)
    {
        if (Status != ApprovalGrantStatus.Consumed)
            throw new InvalidOperationException($"Only a Consumed grant can have an outcome (was {Status}).");
        if (Outcome is not null)
            throw new InvalidOperationException("This grant's outcome was already recorded.");

        Outcome = succeeded ? ApprovalGrantOutcome.Succeeded : ApprovalGrantOutcome.Failed;
    }

    public void Expire()
    {
        if (Status != ApprovalGrantStatus.Active)
            throw new InvalidOperationException($"Only an Active grant can expire (was {Status}).");
        Status = ApprovalGrantStatus.Expired;
    }

    /// <summary>The owner rejected the proposal while this grant was still Active (a race between approve and
    /// reject) — the background executor must not act on it.</summary>
    public void Revoke()
    {
        if (Status != ApprovalGrantStatus.Active)
            throw new InvalidOperationException($"Only an Active grant can be revoked (was {Status}).");
        Status = ApprovalGrantStatus.Revoked;
    }
}
