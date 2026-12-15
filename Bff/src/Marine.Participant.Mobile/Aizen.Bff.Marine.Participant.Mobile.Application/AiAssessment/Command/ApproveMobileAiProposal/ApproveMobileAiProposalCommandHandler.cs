using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Services;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Aizen.Core.CQRS.Handler;
using Aizen.Core.CQRS.Message;
using Aizen.Core.Infrastructure.Exception;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

public sealed class ApproveMobileAiProposalCommandHandler
    : AizenCommandHandler<ApproveMobileAiProposalCommand, MobileAiAssessmentDto>
{
    private readonly IParticipantProfileResolver _resolver;
    private readonly IMarineIntelligenceRemoteCall _mi;

    public ApproveMobileAiProposalCommandHandler(IParticipantProfileResolver resolver, IMarineIntelligenceRemoteCall mi)
    {
        _resolver = resolver;
        _mi = mi;
    }

    public override async Task<MobileAiAssessmentDto?> Handle(
        ApproveMobileAiProposalCommand request, CancellationToken cancellationToken)
    {
        var resolution = await _resolver.ResolveAsync(cancellationToken);
        if (resolution.ProfileId is not > 0)
            throw new AizenBusinessException("No participant profile is linked to this account yet.");

        if (request.Request.ProposalVersion < 1)
            throw new AizenBusinessException("A valid proposal version is required.");

        var response = await _mi.ApproveProposal(
            request.RunId, new MiApproveProposalRemoteRequest(request.Request.ProposalVersion));
        MiRemoteErrorReader.ThrowIfError(response, "assessment-not-found", "Assessment not found.");

        // 202-style fire-and-forget (mi/05): the approved action runs on a background worker, not inline here —
        // see MobileAiAssessmentMapper.Processing for why this does not re-fetch.
        return MobileAiAssessmentMapper.Processing(request.RunId);
    }
}
