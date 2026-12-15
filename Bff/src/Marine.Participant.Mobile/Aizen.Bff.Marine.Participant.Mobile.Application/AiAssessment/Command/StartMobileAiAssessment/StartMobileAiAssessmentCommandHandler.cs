using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Services;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Aizen.Core.CQRS.Handler;
using Aizen.Core.CQRS.Message;
using Aizen.Core.Infrastructure.Exception;
using Microsoft.AspNetCore.Http;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

public sealed class StartMobileAiAssessmentCommandHandler
    : AizenCommandHandler<StartMobileAiAssessmentCommand, MobileAiAssessmentStartDto>
{
    private const int OwnedPageSize = 100;

    private readonly IParticipantProfileResolver _resolver;
    private readonly IParticipantIdentityHolder _holder;
    private readonly IVesselRemoteCall _vessel;
    private readonly IMarineIntelligenceRemoteCall _mi;
    private readonly IMobileAiStartRateLimiter _rateLimiter;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public StartMobileAiAssessmentCommandHandler(
        IParticipantProfileResolver resolver, IParticipantIdentityHolder holder, IVesselRemoteCall vessel,
        IMarineIntelligenceRemoteCall mi, IMobileAiStartRateLimiter rateLimiter,
        IHttpContextAccessor httpContextAccessor)
    {
        _resolver = resolver;
        _holder = holder;
        _vessel = vessel;
        _mi = mi;
        _rateLimiter = rateLimiter;
        _httpContextAccessor = httpContextAccessor;
    }

    public override async Task<MobileAiAssessmentStartDto?> Handle(
        StartMobileAiAssessmentCommand request, CancellationToken cancellationToken)
    {
        var resolution = await _resolver.ResolveAsync(cancellationToken);
        if (resolution.ProfileId is not > 0)
            throw new AizenBusinessException("No participant profile is linked to this account yet.");
        var ownerUserId = _holder.UserId ?? 0;

        var r = request.Request;
        var problemText = (r.ProblemText ?? string.Empty).Trim();
        if (r.VesselId <= 0 || problemText.Length < 10 || problemText.Length > 2000)
            throw new AizenBusinessException("A vessel and a problem description between 10 and 2000 characters are required.");

        // Decision 3: BFF-side UX/load-protection pre-check. MI still checks ownership itself — this is not
        // the security boundary, so a losing race here just means the owner sees the module's own 404 instead.
        var owned = await _vessel.GetUserVessels(0, OwnedPageSize);
        var ownsVessel = owned?.Body?.Vessels?.Items?.Any(v => v.Id == r.VesselId) ?? false;
        if (!ownsVessel)
            throw new MobileAiAssessmentException(404, "vessel-not-found", "Vessel not found.");

        var check = await _rateLimiter.CheckAsync(ownerUserId, cancellationToken);
        if (!check.Allowed)
            throw new MobileAiAssessmentException(
                429, check.DenialCode!, "Too many AI assessments started recently. Please try again later.");

        var language = !string.IsNullOrWhiteSpace(r.Language)
            ? r.Language
            : AcceptLanguageHelper.ResolvePreferred(_httpContextAccessor.HttpContext?.Request.Headers.AcceptLanguage.ToString());

        var response = await _mi.StartAssessment(new MiStartAssessmentRemoteRequest(r.VesselId, problemText, language));
        if (!response.IsSuccessStatusCode || response.Content is null)
            throw new AizenUpstreamException(Guid.NewGuid().ToString(), (int)response.StatusCode);

        var runId = response.Content.RunId;
        await _rateLimiter.RecordStartAsync(ownerUserId, runId, cancellationToken);

        return new MobileAiAssessmentStartDto { RunId = runId, Status = "processing", PollAfterMs = 2000 };
    }
}
