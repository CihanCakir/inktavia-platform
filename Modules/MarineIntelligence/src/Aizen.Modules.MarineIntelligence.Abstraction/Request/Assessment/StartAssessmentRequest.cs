namespace Aizen.Modules.MarineIntelligence.Abstraction.Request.Assessment;

public sealed record StartAssessmentRequest(long VesselId, string ProblemText, string? Language);
