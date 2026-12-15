using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Aizen.Core.CQRS.Message;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

/// <summary>POST /api/v1/mobile/ai-assessments — starts an AI assessment for one of the caller's OWN vessels.
/// Owner id is asserted server-side (never the body); vessel ownership is BFF-gated (decision 3) before MI is
/// ever called; per-owner rate-limited (decision 4).</summary>
public sealed class StartMobileAiAssessmentCommand : AizenCommand<MobileAiAssessmentStartDto>
{
    public StartMobileAiAssessmentCommand(MobileStartAiAssessmentRequest request) => Request = request;
    public MobileStartAiAssessmentRequest Request { get; }
}
