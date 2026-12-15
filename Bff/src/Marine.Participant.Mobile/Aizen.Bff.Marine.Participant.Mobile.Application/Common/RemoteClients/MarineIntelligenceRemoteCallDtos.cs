namespace Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;

// bff-marine-mobile/01 — local copies of MarineIntelligence's owner-surface request/response shapes
// (mi/04 + mi/05). Deliberately NOT a reference to Aizen.Modules.MarineIntelligence.Abstraction — this BFF
// talks to MI exactly like any other downstream HTTP dependency, never shares its types.
// The module controller returns raw IActionResult (not AizenApiResponse<T>), so every method on
// IMarineIntelligenceRemoteCall binds Refit.ApiResponse<T> directly to read the real status code.

public sealed record MiStartAssessmentRemoteRequest(long VesselId, string ProblemText, string? Language);

public sealed record MiAnswerClarificationRemoteRequest(List<string> Answers);

public sealed record MiEditProposalRemoteRequest(
    string Title, string? Description, string ServiceCategoryCode, string Priority,
    string? LocationCityCode, string? LocationMarinaName);

public sealed record MiApproveProposalRemoteRequest(int ProposalVersion);

public sealed record MiSetAiConsentRemoteRequest(bool Granted, string? ConsentTextVersion);

/// <summary>Shared shape for every MI owner action that only ever echoes the run id back
/// (start/answer/approve 202 bodies, edit/reject 200 bodies) — binds either wire shape.</summary>
public sealed record MiRunRefDto(long RunId);

public sealed record MiGetAssessmentResponseDto(
    long RunId, long VesselId, DateTime CreatedAtUtc, string Status, List<string>? Questions,
    MiAssessmentDto? Assessment, string? FailureCode, DateTime? ApprovalExpiresAtUtc);

public sealed record MiAssessmentDto(
    long AssessmentId, string Language, string? Summary, string? ServiceCategoryCode, string? Urgency,
    MiSafetyDto? Safety, List<MiLikelyCauseDto>? LikelyCauses, MiProposalDto Proposal, bool ProposalEditedByOwner,
    double? Confidence, int ProposalVersion, long? ServiceRequestId, string? LastActionError);

public sealed record MiSafetyDto(string Level, string? Advice);

public sealed record MiLikelyCauseDto(string Title, string Likelihood, List<string> Evidence);

public sealed record MiProposalDto(
    string Title, string? Description, string ServiceCategoryCode, string Priority,
    string? LocationCityCode, string? LocationMarinaName);

public sealed record MiGetAiConsentResponseDto(
    bool Granted, string? ConsentTextVersion, DateTime? GrantedAtUtc, DateTime? RevokedAtUtc);

public sealed record MiSetAiConsentResponseDto(bool Granted, string? ConsentTextVersion);
