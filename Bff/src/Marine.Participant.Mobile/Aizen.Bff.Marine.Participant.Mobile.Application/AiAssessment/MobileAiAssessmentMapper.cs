using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

/// <summary>bff-marine-mobile/01 decisions 5–7 — pure static mapping from MI's raw owner-surface shapes to the
/// mobile DTO. Category-name resolution and "unknown status" logging happen in the caller (query handler) so
/// this stays side-effect-free and independently testable.</summary>
public static class MobileAiAssessmentMapper
{
    private const int ProcessingPollAfterMs = 2000;

    public static readonly string[] KnownModuleStatuses =
    {
        "Created", "Running", "Executing", "OutcomeUnknown", "AwaitingUserInput", "AwaitingApproval",
        "Succeeded", "Failed", "Cancelled", "Expired", "NeedsAttention",
    };

    /// <summary>Decision 5. Returns the mobile status string, <c>pollAfterMs</c> (set only for <c>processing</c>),
    /// and whether <paramref name="moduleStatus"/> was unrecognized (caller logs; mapped to <c>processing</c>
    /// regardless).</summary>
    public static (string Status, int? PollAfterMs, bool IsUnknown) MapStatus(
        string moduleStatus, long? serviceRequestId)
    {
        switch (moduleStatus)
        {
            case "Created":
            case "Running":
            case "Executing":
            case "OutcomeUnknown":
                return ("processing", ProcessingPollAfterMs, false);
            case "AwaitingUserInput":
                return ("needs-answer", null, false);
            case "AwaitingApproval":
                return ("awaiting-approval", null, false);
            case "Succeeded":
                return (serviceRequestId is > 0 ? "submitted" : "completed", null, false);
            case "Failed":
                return ("failed", null, false);
            case "Cancelled":
                return ("cancelled", null, false);
            case "Expired":
                return ("expired", null, false);
            case "NeedsAttention":
                return ("under-review", null, false);
            default:
                return ("processing", ProcessingPollAfterMs, true);
        }
    }

    /// <summary>True once <paramref name="mobileStatus"/> is one the active-run cache should stop tracking.</summary>
    public static bool IsTerminal(string mobileStatus) =>
        mobileStatus is "submitted" or "completed" or "failed" or "cancelled" or "expired";

    public static MobileAiAssessmentDto Map(MiGetAssessmentResponseDto module, string? categoryName)
    {
        var (status, pollAfterMs, _) = MapStatus(module.Status, module.Assessment?.ServiceRequestId);

        var dto = new MobileAiAssessmentDto
        {
            RunId = module.RunId,
            VesselId = module.VesselId,
            Status = status,
            PollAfterMs = pollAfterMs,
            Questions = module.Questions,
            FailureCode = module.FailureCode,
            ApprovalExpiresAtUtc = module.ApprovalExpiresAtUtc,
            CreatedAtUtc = module.CreatedAtUtc,
        };

        var a = module.Assessment;
        if (a is null) return dto;

        dto.Language = a.Language;
        dto.Summary = a.Summary;
        dto.Urgency = a.Urgency;
        dto.ProposalEditedByOwner = a.ProposalEditedByOwner;
        dto.ServiceRequestId = a.ServiceRequestId;
        dto.LastActionError = a.LastActionError;

        if (a.ServiceCategoryCode is not null)
            dto.Category = new MobileAiCategoryDto { Code = a.ServiceCategoryCode, Name = categoryName ?? a.ServiceCategoryCode };

        if (a.Safety is not null)
            dto.Safety = new MobileAiSafetyDto { Level = a.Safety.Level, Advice = a.Safety.Advice, Notice = a.Safety.Advice };

        if (a.LikelyCauses is not null)
            dto.LikelyCauses = a.LikelyCauses
                .Select(c => new MobileAiLikelyCauseDto { Title = c.Title, Likelihood = c.Likelihood, Evidence = c.Evidence })
                .ToList();

        dto.Proposal = new MobileAiProposalDto
        {
            Title = a.Proposal.Title,
            Description = a.Proposal.Description,
            CategoryCode = a.Proposal.ServiceCategoryCode,
            Priority = a.Proposal.Priority,
            LocationCityCode = a.Proposal.LocationCityCode,
            LocationMarinaName = a.Proposal.LocationMarinaName,
            Version = a.ProposalVersion,
        };

        return dto;
    }

    /// <summary>Answer/approve are 202-style fire-and-forget (MI re-enqueues, a background worker runs the
    /// executor) — right after either call the run's real DB status can still momentarily read
    /// AwaitingUserInput/AwaitingApproval (the executor hasn't run yet), so a synchronous re-fetch would show a
    /// stale status that contradicts what the scope table expects. Returns the minimal, honest projection
    /// instead of re-fetching: the action was accepted, poll for the real outcome.</summary>
    public static MobileAiAssessmentDto Processing(long runId) => new()
    {
        RunId = runId,
        Status = "processing",
        PollAfterMs = ProcessingPollAfterMs,
    };

    public static MobileAiConsentDto MapConsent(MiGetAiConsentResponseDto module, string currentTextVersion) => new()
    {
        Granted = module.Granted,
        ConsentTextVersion = module.ConsentTextVersion,
        CurrentTextVersion = currentTextVersion,
        GrantedAtUtc = module.GrantedAtUtc,
        RevokedAtUtc = module.RevokedAtUtc,
    };

    public static MobileAiConsentDto MapConsent(MiSetAiConsentResponseDto module, string currentTextVersion) => new()
    {
        Granted = module.Granted,
        ConsentTextVersion = module.ConsentTextVersion,
        CurrentTextVersion = currentTextVersion,
    };
}
