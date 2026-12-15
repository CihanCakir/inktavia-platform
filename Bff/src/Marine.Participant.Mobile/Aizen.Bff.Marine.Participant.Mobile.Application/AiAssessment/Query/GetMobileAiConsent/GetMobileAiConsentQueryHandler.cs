using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Options;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Services;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Aizen.Core.CQRS.Handler;
using Aizen.Core.CQRS.Message;
using Aizen.Core.Infrastructure.Exception;
using Microsoft.Extensions.Options;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

public sealed class GetMobileAiConsentQueryHandler
    : AizenQueryHandler<GetMobileAiConsentQuery, MobileAiConsentDto>
{
    private readonly IParticipantProfileResolver _resolver;
    private readonly IMarineIntelligenceRemoteCall _mi;
    private readonly IOptionsMonitor<MobileAiAssessmentOptions> _options;

    public GetMobileAiConsentQueryHandler(
        IParticipantProfileResolver resolver, IMarineIntelligenceRemoteCall mi,
        IOptionsMonitor<MobileAiAssessmentOptions> options)
    {
        _resolver = resolver;
        _mi = mi;
        _options = options;
    }

    public override async Task<MobileAiConsentDto?> Handle(
        GetMobileAiConsentQuery request, CancellationToken cancellationToken)
    {
        var resolution = await _resolver.ResolveAsync(cancellationToken);
        if (resolution.ProfileId is not > 0)
            throw new AizenBusinessException("No participant profile is linked to this account yet.");

        var response = await _mi.GetAiConsent();
        if (!response.IsSuccessStatusCode || response.Content is null)
            throw new AizenUpstreamException(Guid.NewGuid().ToString(), (int)response.StatusCode);

        return MobileAiAssessmentMapper.MapConsent(response.Content, _options.CurrentValue.ConsentTextVersion);
    }
}
