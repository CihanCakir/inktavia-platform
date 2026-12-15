using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Services;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Aizen.Core.CQRS.Handler;
using Aizen.Core.CQRS.Message;
using Aizen.Core.Infrastructure.Exception;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

public sealed class AnswerMobileAiAssessmentCommandHandler
    : AizenCommandHandler<AnswerMobileAiAssessmentCommand, MobileAiAssessmentDto>
{
    private const int MaxAnswers = 3;
    private const int MaxAnswerLength = 500;

    private readonly IParticipantProfileResolver _resolver;
    private readonly IMarineIntelligenceRemoteCall _mi;

    public AnswerMobileAiAssessmentCommandHandler(IParticipantProfileResolver resolver, IMarineIntelligenceRemoteCall mi)
    {
        _resolver = resolver;
        _mi = mi;
    }

    public override async Task<MobileAiAssessmentDto?> Handle(
        AnswerMobileAiAssessmentCommand request, CancellationToken cancellationToken)
    {
        var resolution = await _resolver.ResolveAsync(cancellationToken);
        if (resolution.ProfileId is not > 0)
            throw new AizenBusinessException("No participant profile is linked to this account yet.");

        var answers = request.Request.Answers ?? new List<string>();
        if (answers.Count == 0 || answers.Count > MaxAnswers || answers.Any(a => string.IsNullOrWhiteSpace(a) || a.Length > MaxAnswerLength))
            throw new AizenBusinessException($"Provide 1 to {MaxAnswers} answers, each up to {MaxAnswerLength} characters.");

        var response = await _mi.AnswerClarification(
            request.RunId, new MiAnswerClarificationRemoteRequest(answers));
        MiRemoteErrorReader.ThrowIfError(response, "assessment-not-found", "Assessment not found.");

        // 202-style fire-and-forget (mi/04): the executor re-runs on a background worker, not inline here —
        // see MobileAiAssessmentMapper.Processing for why this does not re-fetch.
        return MobileAiAssessmentMapper.Processing(request.RunId);
    }
}
