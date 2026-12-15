using System.Text.Json;
using Aizen.Core.CQRS.Handler;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Application.Approval;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Application.Tools;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Approval;
using Aizen.Modules.MarineIntelligence.Domain.Interface.Repository;
using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Aizen.Modules.MarineIntelligence.Application.Commands.Approval.ApproveProposal;

/// <summary>
/// Creates the one-time grant and enqueues execution (mi/05 decisions 2, 3). The grant's
/// <see cref="ApprovalGrantEntity.ArgumentsHash"/> is computed here, from the proposal exactly as it stands at
/// approval time — <c>ToolGateway.InvokeApprovedAsync</c> recomputes it later and refuses on any mismatch.
/// </summary>
public sealed class ApproveProposalCommandHandler : AizenCommandHandler<ApproveProposalCommand, ApproveProposalResponse>
{
    private const string UniqueViolation = "23505";
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerOptions.Web);

    private readonly IAgentRunRepository _runRepository;
    private readonly MarineIntelligenceDbContext _db;
    private readonly IAssessmentRunQueue _queue;
    private readonly IOptions<ApprovalOptions> _options;
    private readonly TimeProvider _timeProvider;

    public ApproveProposalCommandHandler(
        IAgentRunRepository runRepository, MarineIntelligenceDbContext db, IAssessmentRunQueue queue,
        IOptions<ApprovalOptions> options, TimeProvider timeProvider)
    {
        _runRepository = runRepository;
        _db = db;
        _queue = queue;
        _options = options;
        _timeProvider = timeProvider;
    }

    public override async Task<ApproveProposalResponse?> Handle(ApproveProposalCommand request, CancellationToken ct)
    {
        var run = await _runRepository.GetForOwnerAsync(request.RunId, request.OwnerUserId, ct);
        if (run is null) return null; // not found and not-owned are indistinguishable — controller returns 404.

        if (run.Status != AgentRunStatus.AwaitingApproval)
            throw new InvalidAssessmentRunStateException(
                $"Run {request.RunId} is not awaiting approval (status: {run.Status}).", "run-not-awaiting-approval");

        var assessment = await _db.Assessments.FirstOrDefaultAsync(x => x.RunId == request.RunId, ct)
            ?? throw new InvalidOperationException($"Run {request.RunId} has no assessment row.");

        // Decision 2 — the owner approves exactly what they saw; a stale version is 409 proposal-changed.
        if (assessment.ProposalVersion != request.ProposalVersion)
            throw new InvalidAssessmentRunStateException(
                $"The proposal changed since it was shown (expected version {request.ProposalVersion}, now {assessment.ProposalVersion}).",
                "proposal-changed");

        // Fast-path guard for the common sequential case (e.g. a double-tap on the approve button). The
        // unique-active-grant-per-run index (caught below) is what actually closes the race for two genuinely
        // concurrent requests — this just avoids computing a hash and opening a doomed insert for the easy case.
        var hasActiveGrant = await _db.ApprovalGrants
            .AnyAsync(x => x.RunId == request.RunId && x.Status == ApprovalGrantStatus.Active, ct);
        if (hasActiveGrant)
            throw new InvalidAssessmentRunStateException(
                $"Run {request.RunId} already has a pending approval.", "approval-already-pending");

        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var hashableContent = CreateServiceRequestTool.BuildHashableContent(assessment.Proposal, run.OwnerUserId, run.VesselId);
        var argumentsHash = CanonicalJsonHasher.ComputeHash(JsonSerializer.Serialize(hashableContent, WireOptions));

        var grant = ApprovalGrantEntity.Create(
            run.Id, run.OwnerUserId, "create_service_request", "1", AgentActionLevel.ExecuteLow,
            argumentsHash, assessment.ProposalVersion, utcNow, _options.Value.GrantTtl);
        await _db.ApprovalGrants.AddAsync(grant, ct);

        try
        {
            // Explicit save here (not the pipeline's trailing auto-save) so the unique-active-grant-per-run
            // violation from a concurrent approve can be caught and turned into a clean 409, not a 500.
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: UniqueViolation })
        {
            throw new InvalidAssessmentRunStateException(
                $"Run {request.RunId} already has a pending approval.", "approval-already-pending");
        }

        _queue.Enqueue(run.Id);

        return new ApproveProposalResponse(run.Id);
    }
}
