using Aizen.Core.CQRS.Message;

namespace Aizen.Modules.MarineIntelligence.Application.Commands.Assessment.AnswerClarification;

/// <summary>Resumes a run that is <c>AwaitingUserInput</c> with the owner's answers and re-enqueues it.</summary>
public sealed class AnswerClarificationCommand : AizenCommand<AnswerClarificationResponse>
{
    public long OwnerUserId { get; }
    public long RunId { get; }
    public IReadOnlyList<string> Answers { get; }

    public AnswerClarificationCommand(long ownerUserId, long runId, IReadOnlyList<string> answers)
    {
        OwnerUserId = ownerUserId;
        RunId = runId;
        Answers = answers;
    }
}

public sealed record AnswerClarificationResponse(long RunId);
