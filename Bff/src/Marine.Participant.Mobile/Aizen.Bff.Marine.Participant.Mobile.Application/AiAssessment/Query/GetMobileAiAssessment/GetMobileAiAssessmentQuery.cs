using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Aizen.Core.CQRS.Message;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

/// <summary>GET /api/v1/mobile/ai-assessments/{runId} — poll. Owner-scoped: MI itself returns 404 for another
/// owner's run (decision 2), so there is no separate BFF-side ownership gate on this by-run call.</summary>
public sealed class GetMobileAiAssessmentQuery : AizenQuery<MobileAiAssessmentDto>
{
    public GetMobileAiAssessmentQuery(long runId) => RunId = runId;
    public long RunId { get; }
}
