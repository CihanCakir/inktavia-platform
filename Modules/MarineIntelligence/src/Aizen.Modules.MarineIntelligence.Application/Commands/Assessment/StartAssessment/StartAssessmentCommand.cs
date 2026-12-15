using Aizen.Core.CQRS.Message;

namespace Aizen.Modules.MarineIntelligence.Application.Commands.Assessment.StartAssessment;

/// <summary>Creates the run and enqueues it; returns immediately (202-style) — the background executor
/// (<c>AssessmentExecutor</c>) drives the actual model work.</summary>
public sealed class StartAssessmentCommand : AizenCommand<StartAssessmentResponse>
{
    public long OwnerUserId { get; }
    public long VesselId { get; }
    public string ProblemText { get; }
    public string? Language { get; }

    public StartAssessmentCommand(long ownerUserId, long vesselId, string problemText, string? language)
    {
        OwnerUserId = ownerUserId;
        VesselId = vesselId;
        ProblemText = problemText;
        Language = language;
    }
}

public sealed record StartAssessmentResponse(long RunId);
