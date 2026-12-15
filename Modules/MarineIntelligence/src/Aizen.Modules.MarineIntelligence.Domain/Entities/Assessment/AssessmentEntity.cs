using Aizen.Core.Domain;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;

namespace Aizen.Modules.MarineIntelligence.Domain.Entities.Assessment;

/// <summary>
/// The finished result of one assessment run (marine-intelligence/04): what the owner asked, what the model
/// found, and the service-request proposal the owner can edit and approve (marine-intelligence/05). Created once,
/// when the assessment step of the run succeeds — the run itself then moves on to <c>AwaitingApproval</c>, not
/// terminal <c>Succeeded</c>, until the owner approves (mi/05 decision 1). All JSON-valued fields hold
/// pre-serialized text set by the caller — this entity never serializes anything itself (same convention as
/// <c>AiInvocationEntity</c>/Notification's MetadataJson). Text fields are always the REDACTED text (decision 8)
/// — raw owner text never reaches this table.
/// </summary>
[DocumentationInfo("Assessment entity", "Finished assessment result + editable service-request proposal for one run.")]
[NoMessagebusSync]
public sealed class AssessmentEntity : AizenEntityWithAudit
{
    private AssessmentEntity() { }

    public long RunId { get; private set; }
    public long OwnerUserId { get; private set; }
    public long VesselId { get; private set; }
    public string Language { get; private set; } = default!;
    public string ProblemTextRedacted { get; private set; } = default!;
    public string? ClarificationQuestionsJson { get; private set; }
    public string? ClarificationAnswersRedactedJson { get; private set; }

    /// <summary>The validated <c>AssessmentOutput</c>, serialized.</summary>
    public string OutputJson { get; private set; } = default!;
    public string ModelId { get; private set; } = default!;
    public string? PromptId { get; private set; }
    public int? PromptVersion { get; private set; }
    public AssessmentSafetyLevel SafetyLevel { get; private set; }

    public AssessmentProposal Proposal { get; private set; } = default!;
    public bool ProposalEditedByOwner { get; private set; }

    /// <summary>The proposal exactly as the model produced it, captured once on the owner's first edit.</summary>
    public string? OriginalProposalJson { get; private set; }

    /// <summary>Starts at 1, +1 on every edit (mi/05 decision 2). <c>approve</c> carries the version the owner
    /// saw; a mismatch is <c>409 proposal-changed</c> — the owner approves exactly what they saw.</summary>
    public int ProposalVersion { get; private set; }

    /// <summary>Set once the agent-created SR exists (mi/05 decision 8). Null until then.</summary>
    public long? ServiceRequestId { get; private set; }

    /// <summary>The code from the last failed approved action (mi/05 decisions 8, 9) — cleared on the next
    /// successful approve/edit cycle's own failure or on success. Shown to the owner so they know why a previous
    /// approval did not go through.</summary>
    public string? LastActionError { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public static AssessmentEntity Create(
        long runId, long ownerUserId, long vesselId, string language, string problemTextRedacted,
        string? clarificationQuestionsJson, string? clarificationAnswersRedactedJson,
        string outputJson, string modelId, string? promptId, int? promptVersion,
        AssessmentSafetyLevel safetyLevel, AssessmentProposal proposal, DateTime utcNow)
    {
        if (runId <= 0) throw new ArgumentOutOfRangeException(nameof(runId));
        if (ownerUserId <= 0) throw new ArgumentOutOfRangeException(nameof(ownerUserId));
        if (vesselId <= 0) throw new ArgumentOutOfRangeException(nameof(vesselId));
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        ArgumentException.ThrowIfNullOrWhiteSpace(problemTextRedacted);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputJson);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelId);
        ArgumentNullException.ThrowIfNull(proposal);

        return new AssessmentEntity
        {
            RunId = runId,
            OwnerUserId = ownerUserId,
            VesselId = vesselId,
            Language = language,
            ProblemTextRedacted = problemTextRedacted,
            ClarificationQuestionsJson = clarificationQuestionsJson,
            ClarificationAnswersRedactedJson = clarificationAnswersRedactedJson,
            OutputJson = outputJson,
            ModelId = modelId,
            PromptId = promptId,
            PromptVersion = promptVersion,
            SafetyLevel = safetyLevel,
            Proposal = proposal,
            ProposalEditedByOwner = false,
            ProposalVersion = 1,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
            IsActive = true,
        };
    }

    /// <summary>
    /// Owner edits the proposal while the run is <c>AwaitingApproval</c> (checked by the caller — this entity has
    /// no run-status of its own). Validates like <see cref="AssessmentProposal.Create"/>, keeps the original
    /// proposal (as it was before this call) exactly once, and bumps <see cref="ProposalVersion"/> so a stale
    /// <c>approve</c> is rejected (mi/05 decision 2). <paramref name="currentProposalJson"/> is the caller's
    /// serialization of <see cref="Proposal"/> taken BEFORE this call — used only the first time.
    /// </summary>
    public void EditProposal(
        string title, string? description, string serviceCategoryCode, AssessmentPriority priority,
        string? locationCityCode, string? locationMarinaName, string currentProposalJson, DateTime utcNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(currentProposalJson);
        if (!ProposalEditedByOwner)
        {
            OriginalProposalJson = currentProposalJson;
            ProposalEditedByOwner = true;
        }

        Proposal.Update(title, description, serviceCategoryCode, priority, locationCityCode, locationMarinaName);
        ProposalVersion++;
        UpdatedAtUtc = utcNow;
    }

    /// <summary>Set once the agent-created SR exists (2xx outcome, decision 8/9).</summary>
    public void SetServiceRequestId(long serviceRequestId)
    {
        if (serviceRequestId <= 0) throw new ArgumentOutOfRangeException(nameof(serviceRequestId));
        ServiceRequestId = serviceRequestId;
    }

    /// <summary>Records why the last approved action did not go through (422/404/401 outcomes, decisions 8/9).
    /// Null code clears it (set on the next successful approve).</summary>
    public void SetLastActionError(string? code) => LastActionError = code;
}
