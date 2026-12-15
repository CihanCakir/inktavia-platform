using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Aizen.Core.CQRS.Message;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

/// <summary>PUT /api/v1/mobile/ai-consent — grant/revoke AI-training consent (decision 9). Granting with a
/// version other than the current configured one → 400 <c>consent-version-mismatch</c>.</summary>
public sealed class SetMobileAiConsentCommand : AizenCommand<MobileAiConsentDto>
{
    public SetMobileAiConsentCommand(MobileSetAiConsentRequest request) => Request = request;
    public MobileSetAiConsentRequest Request { get; }
}
