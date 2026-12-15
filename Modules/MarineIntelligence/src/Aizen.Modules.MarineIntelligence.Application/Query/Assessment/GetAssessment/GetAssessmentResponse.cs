namespace Aizen.Modules.MarineIntelligence.Application.Query.Assessment.GetAssessment;

/// <summary>Never returns another owner's run — not-owned and not-existing both resolve to null (404).</summary>
public sealed record GetAssessmentResponse(
    long RunId,
    long VesselId,                               // bff-marine-mobile/01 follow-up: the BFF has no other way to know this
    DateTime CreatedAtUtc,                        // bff-marine-mobile/01 follow-up: ditto, for the mobile DTO's createdAtUtc
    string Status,                              // AgentRunStatus, as a string
    IReadOnlyList<string>? Questions,           // set only while AwaitingUserInput
    AssessmentResponseDto? Assessment,          // set while AwaitingApproval or once Succeeded
    string? FailureCode,                        // set only once Failed
    DateTime? ApprovalExpiresAtUtc);            // set only while AwaitingApproval (mi/05)

public sealed record AssessmentResponseDto(
    long AssessmentId,
    string Language,
    string? Summary,
    string? ServiceCategoryCode,
    string? Urgency,
    AssessmentSafetyDto? Safety,
    IReadOnlyList<LikelyCauseDto>? LikelyCauses,
    ProposalDto Proposal,
    bool ProposalEditedByOwner,
    double? Confidence,
    int ProposalVersion,                        // mi/05 decision 2 — approve must echo this back
    long? ServiceRequestId,                     // mi/05 decision 8 — set once the SR exists
    string? LastActionError);                   // mi/05 decisions 8/9 — why the last approved action didn't go through

public sealed record AssessmentSafetyDto(string Level, string? Advice);

public sealed record LikelyCauseDto(string Title, string Likelihood, IReadOnlyList<string> Evidence);

public sealed record ProposalDto(
    string Title, string? Description, string ServiceCategoryCode, string Priority,
    string? LocationCityCode, string? LocationMarinaName);
