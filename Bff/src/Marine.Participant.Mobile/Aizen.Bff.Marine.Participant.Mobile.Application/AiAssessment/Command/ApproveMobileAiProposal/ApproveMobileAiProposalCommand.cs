using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Aizen.Core.CQRS.Message;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

/// <summary>POST /api/v1/mobile/ai-assessments/{runId}/approve — owner approves exactly the proposal version
/// they saw (mi/05 decision 2). 409 <c>proposal-changed</c> on a stale version; 409
/// <c>approval-already-pending</c> on a losing race with a concurrent approve (module codes passed through).
/// This is the ONLY surface in this BFF (or anywhere mobile-facing) that can cause MI to create a
/// ServiceRequest — CARGODRY_SUPPLY stays impossible on both sides (MI's own category exclusion + this spec
/// never exposes a category picker that is not an echo of MI's own proposal).</summary>
public sealed class ApproveMobileAiProposalCommand : AizenCommand<MobileAiAssessmentDto>
{
    public ApproveMobileAiProposalCommand(long runId, MobileApproveAiProposalRequest request)
    {
        RunId = runId;
        Request = request;
    }

    public long RunId { get; }
    public MobileApproveAiProposalRequest Request { get; }
}
