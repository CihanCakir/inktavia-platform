namespace Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;

// bff-marine-mobile/01 — the owner mobile app's typed, cost-free surface over the MarineIntelligence owner
// endpoints (mi/04 + mi/05). Decision 6: exactly what the app needs, nothing else. NEVER on these DTOs: model
// id, prompt id/version, confidence, executor/lease data, owner id, raw module enums as numbers, the training
// example, ledger or cost data.

public sealed class MobileStartAiAssessmentRequest
{
    public long VesselId { get; set; }
    public string ProblemText { get; set; } = default!;
    /// <summary>Optional — falls back to the first of tr|en|ar in Accept-Language, else omitted (MI detects).</summary>
    public string? Language { get; set; }
}

/// <summary>POST / response — the app immediately starts polling GET /{runId}.</summary>
public sealed class MobileAiAssessmentStartDto
{
    public long RunId { get; set; }
    public string Status { get; set; } = "processing";
    public int? PollAfterMs { get; set; }
}

public sealed class MobileAnswerAiAssessmentRequest
{
    public List<string> Answers { get; set; } = new();
}

public sealed class MobileEditAiProposalRequest
{
    public string Title { get; set; } = default!;
    public string? Description { get; set; }
    public string CategoryCode { get; set; } = default!;
    public string Priority { get; set; } = default!;
    public string? LocationCityCode { get; set; }
    public string? LocationMarinaName { get; set; }
}

public sealed class MobileApproveAiProposalRequest
{
    public int ProposalVersion { get; set; }
}

/// <summary>The full polled/returned assessment shape (decision 6). <c>Assessment</c>-only fields are null while
/// <c>processing</c>/<c>needs-answer</c>.</summary>
public sealed class MobileAiAssessmentDto
{
    public long RunId { get; set; }
    public long VesselId { get; set; }
    /// <summary>Mobile status model (decision 5) — stable string for the app, never the raw module enum.</summary>
    public string Status { get; set; } = default!;
    /// <summary>Only set while <c>processing</c>; null otherwise.</summary>
    public int? PollAfterMs { get; set; }
    public string? Language { get; set; }
    /// <summary>Set only while <c>needs-answer</c>.</summary>
    public List<string>? Questions { get; set; }
    public string? Summary { get; set; }
    public MobileAiCategoryDto? Category { get; set; }
    public string? Urgency { get; set; }
    public MobileAiSafetyDto? Safety { get; set; }
    public List<MobileAiLikelyCauseDto>? LikelyCauses { get; set; }
    public MobileAiProposalDto? Proposal { get; set; }
    public bool ProposalEditedByOwner { get; set; }
    /// <summary>Set only while <c>awaiting-approval</c>.</summary>
    public DateTime? ApprovalExpiresAtUtc { get; set; }
    /// <summary>Set once <c>submitted</c>.</summary>
    public long? ServiceRequestId { get; set; }
    public string? LastActionError { get; set; }
    /// <summary>Set only once <c>failed</c>.</summary>
    public string? FailureCode { get; set; }
    /// <summary>Best-effort: sourced from the BFF's own start-time cache (MI's GetAssessmentResponse carries no
    /// created-at field) — null if the cache entry is missing (e.g. long expired, cache flush, BFF restart
    /// between start and this poll).</summary>
    public DateTime? CreatedAtUtc { get; set; }
}

public sealed class MobileAiCategoryDto
{
    public string Code { get; set; } = default!;
    public string Name { get; set; } = default!;
}

public sealed class MobileAiSafetyDto
{
    public string Level { get; set; } = default!;
    public string? Advice { get; set; }
    /// <summary>The server safety text. MI's AssessmentSafetyDto has no distinct "notice" field — this mirrors
    /// <c>Advice</c> (the only candidate) rather than inventing a second copy of the same text.</summary>
    public string? Notice { get; set; }
}

public sealed class MobileAiLikelyCauseDto
{
    public string Title { get; set; } = default!;
    public string Likelihood { get; set; } = default!;
    /// <summary>Reference codes — the app localizes them, never pre-localized text from the BFF.</summary>
    public List<string> Evidence { get; set; } = new();
}

public sealed class MobileAiProposalDto
{
    public string Title { get; set; } = default!;
    public string? Description { get; set; }
    public string CategoryCode { get; set; } = default!;
    public string Priority { get; set; } = default!;
    public string? LocationCityCode { get; set; }
    public string? LocationMarinaName { get; set; }
    public int Version { get; set; }
}

public sealed class MobileAiConsentDto
{
    public bool Granted { get; set; }
    public string? ConsentTextVersion { get; set; }
    public string CurrentTextVersion { get; set; } = default!;
    public DateTime? GrantedAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
}

public sealed class MobileSetAiConsentRequest
{
    public bool Granted { get; set; }
    public string? ConsentTextVersion { get; set; }
}
