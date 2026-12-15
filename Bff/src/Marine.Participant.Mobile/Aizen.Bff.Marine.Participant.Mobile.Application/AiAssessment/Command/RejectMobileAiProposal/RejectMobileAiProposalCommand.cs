using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Aizen.Core.CQRS.Message;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

/// <summary>POST /api/v1/mobile/ai-assessments/{runId}/reject — owner rejects the proposal; MI cancels the run
/// synchronously (same request), so the re-fetched DTO genuinely reflects status <c>cancelled</c>.</summary>
public sealed class RejectMobileAiProposalCommand : AizenCommand<MobileAiAssessmentDto>
{
    public RejectMobileAiProposalCommand(long runId) => RunId = runId;
    public long RunId { get; }
}
