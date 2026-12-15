using Aizen.Core.CQRS.Message;

namespace Aizen.Modules.MarineIntelligence.Application.Commands.Approval.ApproveProposal;

/// <summary>Owner approves exactly the proposal they saw (mi/05 decision 2): creates a one-time
/// <c>ApprovalGrantEntity</c> and enqueues execution. Returns immediately (202-style).</summary>
public sealed class ApproveProposalCommand : AizenCommand<ApproveProposalResponse>
{
    public long OwnerUserId { get; }
    public long RunId { get; }
    public int ProposalVersion { get; }

    public ApproveProposalCommand(long ownerUserId, long runId, int proposalVersion)
    {
        OwnerUserId = ownerUserId;
        RunId = runId;
        ProposalVersion = proposalVersion;
    }
}

public sealed record ApproveProposalResponse(long RunId);
