using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Aizen.Core.CQRS.Message;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

/// <summary>GET /api/v1/mobile/ai-consent — passthrough (decision 9).</summary>
public sealed class GetMobileAiConsentQuery : AizenQuery<MobileAiConsentDto>
{
}
