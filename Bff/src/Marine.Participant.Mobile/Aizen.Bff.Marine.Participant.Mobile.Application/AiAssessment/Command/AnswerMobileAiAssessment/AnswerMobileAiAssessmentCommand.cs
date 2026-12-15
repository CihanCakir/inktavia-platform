using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Aizen.Core.CQRS.Message;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

/// <summary>POST /api/v1/mobile/ai-assessments/{runId}/answers — answers MI's clarifying question(s).
/// 409 when the run is not currently awaiting an answer (module code passed through).</summary>
public sealed class AnswerMobileAiAssessmentCommand : AizenCommand<MobileAiAssessmentDto>
{
    public AnswerMobileAiAssessmentCommand(long runId, MobileAnswerAiAssessmentRequest request)
    {
        RunId = runId;
        Request = request;
    }

    public long RunId { get; }
    public MobileAnswerAiAssessmentRequest Request { get; }
}
