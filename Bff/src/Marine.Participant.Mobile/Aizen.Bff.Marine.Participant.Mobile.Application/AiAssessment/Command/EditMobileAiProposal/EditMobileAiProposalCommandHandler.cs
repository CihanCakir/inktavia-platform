using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Services;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Aizen.Core.CQRS.Handler;
using Aizen.Core.CQRS.Message;
using Aizen.Core.Infrastructure.Exception;
using Microsoft.AspNetCore.Http;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

public sealed class EditMobileAiProposalCommandHandler
    : AizenCommandHandler<EditMobileAiProposalCommand, MobileAiAssessmentDto>
{
    private const int MaxTitleLength = 120;
    private const int MaxDescriptionLength = 2000;

    private readonly IParticipantProfileResolver _resolver;
    private readonly IParticipantIdentityHolder _holder;
    private readonly IMarineIntelligenceRemoteCall _mi;
    private readonly MobileAiAssessmentReader _reader;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public EditMobileAiProposalCommandHandler(
        IParticipantProfileResolver resolver, IParticipantIdentityHolder holder, IMarineIntelligenceRemoteCall mi,
        MobileAiAssessmentReader reader, IHttpContextAccessor httpContextAccessor)
    {
        _resolver = resolver;
        _holder = holder;
        _mi = mi;
        _reader = reader;
        _httpContextAccessor = httpContextAccessor;
    }

    public override async Task<MobileAiAssessmentDto?> Handle(
        EditMobileAiProposalCommand request, CancellationToken cancellationToken)
    {
        var resolution = await _resolver.ResolveAsync(cancellationToken);
        if (resolution.ProfileId is not > 0)
            throw new AizenBusinessException("No participant profile is linked to this account yet.");
        var ownerUserId = _holder.UserId ?? 0;

        var r = request.Request;
        var title = (r.Title ?? string.Empty).Trim();
        if (title.Length == 0 || title.Length > MaxTitleLength)
            throw new AizenBusinessException($"The title must be 1 to {MaxTitleLength} characters.");
        if (r.Description is { Length: > MaxDescriptionLength })
            throw new AizenBusinessException($"The description must be at most {MaxDescriptionLength} characters.");
        if (string.IsNullOrWhiteSpace(r.CategoryCode))
            throw new AizenBusinessException("A service category is required.");
        if (string.IsNullOrWhiteSpace(r.Priority))
            throw new AizenBusinessException("A priority is required.");

        var response = await _mi.EditProposal(request.RunId, new MiEditProposalRemoteRequest(
            title, r.Description, r.CategoryCode, r.Priority, r.LocationCityCode, r.LocationMarinaName));
        MiRemoteErrorReader.ThrowIfError(response, "assessment-not-found", "Assessment not found.");

        var language = AcceptLanguageHelper.ResolvePreferred(
            _httpContextAccessor.HttpContext?.Request.Headers.AcceptLanguage.ToString());
        return await _reader.ReadAsync(ownerUserId, request.RunId, language, cancellationToken);
    }
}
