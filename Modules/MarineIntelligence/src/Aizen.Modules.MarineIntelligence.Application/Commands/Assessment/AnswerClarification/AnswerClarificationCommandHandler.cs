using System.Text.Json;
using Aizen.Core.AI.Abstraction.Privacy;
using Aizen.Core.CQRS.Handler;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Domain.Interface.Repository;
using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.MarineIntelligence.Application.Commands.Assessment.AnswerClarification;

public sealed class AnswerClarificationCommandHandler
    : AizenCommandHandler<AnswerClarificationCommand, AnswerClarificationResponse>
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerOptions.Web);

    private readonly IAgentRunRepository _runRepository;
    private readonly MarineIntelligenceDbContext _db;
    private readonly ISensitiveDataRedactor _redactor;
    private readonly IAssessmentRunQueue _queue;
    private readonly TimeProvider _timeProvider;

    public AnswerClarificationCommandHandler(
        IAgentRunRepository runRepository, MarineIntelligenceDbContext db, ISensitiveDataRedactor redactor,
        IAssessmentRunQueue queue, TimeProvider timeProvider)
    {
        _runRepository = runRepository;
        _db = db;
        _redactor = redactor;
        _queue = queue;
        _timeProvider = timeProvider;
    }

    public override async Task<AnswerClarificationResponse?> Handle(AnswerClarificationCommand request, CancellationToken ct)
    {
        var run = await _runRepository.GetForOwnerAsync(request.RunId, request.OwnerUserId, ct);
        if (run is null) return null; // not found and not-owned are indistinguishable — controller returns 404.

        if (run.Status != AgentRunStatus.AwaitingUserInput)
            throw new InvalidAssessmentRunStateException(
                $"Run {request.RunId} is not awaiting clarification (status: {run.Status}).");

        var input = await _db.AgentRunInputs.FirstOrDefaultAsync(x => x.AgentRunId == request.RunId, ct)
            ?? throw new InvalidOperationException($"Run {request.RunId} has no input row.");

        // Decision 8 — redacted before storage.
        var answersRedacted = request.Answers.Select(a => _redactor.Redact(a).Text).ToList();
        input.SetClarificationAnswers(JsonSerializer.Serialize(answersRedacted, WireOptions));

        run.ResumeWithUserInput(_timeProvider.GetUtcNow().UtcDateTime);

        _queue.Enqueue(run.Id);

        return new AnswerClarificationResponse(run.Id);
    }
}
