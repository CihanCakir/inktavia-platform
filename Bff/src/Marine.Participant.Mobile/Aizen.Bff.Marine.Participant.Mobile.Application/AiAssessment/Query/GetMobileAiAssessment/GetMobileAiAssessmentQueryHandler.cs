using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Services;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Aizen.Core.CQRS.Handler;
using Aizen.Core.CQRS.Message;
using Aizen.Core.Infrastructure.Exception;
using Microsoft.AspNetCore.Http;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

public sealed class GetMobileAiAssessmentQueryHandler
    : AizenQueryHandler<GetMobileAiAssessmentQuery, MobileAiAssessmentDto>
{
    private readonly IParticipantProfileResolver _resolver;
    private readonly IParticipantIdentityHolder _holder;
    private readonly MobileAiAssessmentReader _reader;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public GetMobileAiAssessmentQueryHandler(
        IParticipantProfileResolver resolver, IParticipantIdentityHolder holder, MobileAiAssessmentReader reader,
        IHttpContextAccessor httpContextAccessor)
    {
        _resolver = resolver;
        _holder = holder;
        _reader = reader;
        _httpContextAccessor = httpContextAccessor;
    }

    public override async Task<MobileAiAssessmentDto?> Handle(
        GetMobileAiAssessmentQuery request, CancellationToken cancellationToken)
    {
        var resolution = await _resolver.ResolveAsync(cancellationToken);
        if (resolution.ProfileId is not > 0)
            throw new AizenBusinessException("No participant profile is linked to this account yet.");
        var ownerUserId = _holder.UserId ?? 0;

        var language = AcceptLanguageHelper.ResolvePreferred(
            _httpContextAccessor.HttpContext?.Request.Headers.AcceptLanguage.ToString());

        return await _reader.ReadAsync(ownerUserId, request.RunId, language, cancellationToken);
    }
}
