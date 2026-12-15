using Aizen.Core.CQRS.Handler;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Domain.Interface.Repository;
using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.MarineIntelligence.Application.Commands.Approval.RejectProposal;

public sealed class RejectProposalCommandHandler : AizenCommandHandler<RejectProposalCommand, RejectProposalResponse>
{
    private readonly IAgentRunRepository _runRepository;
    private readonly MarineIntelligenceDbContext _db;
    private readonly TimeProvider _timeProvider;

    public RejectProposalCommandHandler(
        IAgentRunRepository runRepository, MarineIntelligenceDbContext db, TimeProvider timeProvider)
    {
        _runRepository = runRepository;
        _db = db;
        _timeProvider = timeProvider;
    }

    public override async Task<RejectProposalResponse?> Handle(RejectProposalCommand request, CancellationToken ct)
    {
        var run = await _runRepository.GetForOwnerAsync(request.RunId, request.OwnerUserId, ct);
        if (run is null) return null; // not found and not-owned are indistinguishable — controller returns 404.

        if (run.Status != AgentRunStatus.AwaitingApproval)
            throw new InvalidAssessmentRunStateException(
                $"Run {request.RunId} is not awaiting approval (status: {run.Status}).", "run-not-awaiting-approval");

        // A race between approve and reject: revoke any still-Active grant so the background executor, if it
        // wakes up after this, never acts on it.
        var activeGrant = await _db.ApprovalGrants
            .FirstOrDefaultAsync(x => x.RunId == request.RunId && x.Status == ApprovalGrantStatus.Active, ct);
        activeGrant?.Revoke();

        run.Cancel(_timeProvider.GetUtcNow().UtcDateTime);

        return new RejectProposalResponse(run.Id);
    }
}
