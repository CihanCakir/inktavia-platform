using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Aizen.Core.CQRS.Message;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

/// <summary>PUT /api/v1/mobile/ai-assessments/{runId}/proposal — owner edits the proposal before approving.
/// 409 <c>proposal-locked</c> once an approval grant exists (mi/05 decision 1); 409 <c>run-not-awaiting-approval</c>
/// outside that window (module codes passed through verbatim).</summary>
public sealed class EditMobileAiProposalCommand : AizenCommand<MobileAiAssessmentDto>
{
    public EditMobileAiProposalCommand(long runId, MobileEditAiProposalRequest request)
    {
        RunId = runId;
        Request = request;
    }

    public long RunId { get; }
    public MobileEditAiProposalRequest Request { get; }
}
