using Aizen.Core.CQRS.Message;

namespace Aizen.Modules.MarineIntelligence.Application.Commands.Approval.RejectProposal;

/// <summary>Owner rejects the proposal while the run is <c>AwaitingApproval</c> — cancels the run.</summary>
public sealed class RejectProposalCommand : AizenCommand<RejectProposalResponse>
{
    public long OwnerUserId { get; }
    public long RunId { get; }

    public RejectProposalCommand(long ownerUserId, long runId)
    {
        OwnerUserId = ownerUserId;
        RunId = runId;
    }
}

public sealed record RejectProposalResponse(long RunId);
