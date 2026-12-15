using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Options;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Services;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Aizen.Core.CQRS.Handler;
using Aizen.Core.CQRS.Message;
using Aizen.Core.Infrastructure.Exception;
using Microsoft.Extensions.Options;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

public sealed class SetMobileAiConsentCommandHandler
    : AizenCommandHandler<SetMobileAiConsentCommand, MobileAiConsentDto>
{
    private readonly IParticipantProfileResolver _resolver;
    private readonly IMarineIntelligenceRemoteCall _mi;
    private readonly IOptionsMonitor<MobileAiAssessmentOptions> _options;

    public SetMobileAiConsentCommandHandler(
        IParticipantProfileResolver resolver, IMarineIntelligenceRemoteCall mi,
        IOptionsMonitor<MobileAiAssessmentOptions> options)
    {
        _resolver = resolver;
        _mi = mi;
        _options = options;
    }

    public override async Task<MobileAiConsentDto?> Handle(
        SetMobileAiConsentCommand request, CancellationToken cancellationToken)
    {
        var resolution = await _resolver.ResolveAsync(cancellationToken);
        if (resolution.ProfileId is not > 0)
            throw new AizenBusinessException("No participant profile is linked to this account yet.");

        var r = request.Request;
        var currentTextVersion = _options.CurrentValue.ConsentTextVersion;
        if (r.Granted && !string.Equals(r.ConsentTextVersion, currentTextVersion, StringComparison.Ordinal))
            throw new MobileAiAssessmentException(
                400, "consent-version-mismatch",
                $"Granting requires the current consent text version ({currentTextVersion}).");

        var response = await _mi.SetAiConsent(new MiSetAiConsentRemoteRequest(r.Granted, r.ConsentTextVersion));
        if (!response.IsSuccessStatusCode || response.Content is null)
            throw new AizenUpstreamException(Guid.NewGuid().ToString(), (int)response.StatusCode);

        return MobileAiAssessmentMapper.MapConsent(response.Content, currentTextVersion);
    }
}
