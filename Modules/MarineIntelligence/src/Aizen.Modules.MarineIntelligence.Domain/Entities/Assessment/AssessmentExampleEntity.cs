using Aizen.Core.Domain;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;

namespace Aizen.Modules.MarineIntelligence.Domain.Entities.Assessment;

/// <summary>
/// One training/eval example (marine-intelligence/04 §4.1), captured only when the owner had AI-training
/// consent at the time the assessment finished (decision 9). All JSON fields hold pre-serialized text set by
/// the caller. <see cref="ProviderFindingJson"/> and <see cref="Outcome"/> are filled by a later spec (SR
/// completion); nothing here writes them yet.
/// </summary>
[DocumentationInfo("Assessment example entity", "One training/eval example captured from a consenting owner's assessment.")]
[NoMessagebusSync]
public sealed class AssessmentExampleEntity : AizenEntityWithAudit
{
    private AssessmentExampleEntity() { }

    public long AssessmentId { get; private set; }
    public long OwnerUserId { get; private set; }
    public string Language { get; private set; } = default!;
    public AssessmentExampleChannel Channel { get; private set; }
    public string ProblemTextRedacted { get; private set; } = default!;

    /// <summary>The minimized vessel-context DTO the tool call returned, serialized.</summary>
    public string VesselContextJson { get; private set; } = default!;
    public string ModelOutputJson { get; private set; } = default!;
    public string ModelId { get; private set; } = default!;
    public int? PromptVersion { get; private set; }
    public string? OwnerEditedProposalJson { get; private set; }

    /// <summary>Later spec (SR completion). Null until then.</summary>
    public string? ProviderFindingJson { get; private set; }

    /// <summary>Later spec (SR completion). Null until then.</summary>
    public string? Outcome { get; private set; }

    /// <summary>The agent-created SR this example led to (marine-intelligence/05). Null until approved+created.</summary>
    public long? ServiceRequestId { get; private set; }

    public string ConsentTextVersion { get; private set; } = default!;
    public AssessmentExampleLabelStatus LabelStatus { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public static AssessmentExampleEntity Create(
        long assessmentId, long ownerUserId, string language, AssessmentExampleChannel channel,
        string problemTextRedacted, string vesselContextJson, string modelOutputJson, string modelId,
        int? promptVersion, string consentTextVersion, DateTime utcNow)
    {
        if (assessmentId <= 0) throw new ArgumentOutOfRangeException(nameof(assessmentId));
        if (ownerUserId <= 0) throw new ArgumentOutOfRangeException(nameof(ownerUserId));
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        ArgumentException.ThrowIfNullOrWhiteSpace(problemTextRedacted);
        ArgumentException.ThrowIfNullOrWhiteSpace(vesselContextJson);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelOutputJson);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelId);
        ArgumentException.ThrowIfNullOrWhiteSpace(consentTextVersion);

        return new AssessmentExampleEntity
        {
            AssessmentId = assessmentId,
            OwnerUserId = ownerUserId,
            Language = language,
            Channel = channel,
            ProblemTextRedacted = problemTextRedacted,
            VesselContextJson = vesselContextJson,
            ModelOutputJson = modelOutputJson,
            ModelId = modelId,
            PromptVersion = promptVersion,
            ConsentTextVersion = consentTextVersion,
            LabelStatus = AssessmentExampleLabelStatus.Raw,
            CreatedAtUtc = utcNow,
            IsActive = true,
        };
    }

    public void SetOwnerEditedProposal(string ownerEditedProposalJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerEditedProposalJson);
        OwnerEditedProposalJson = ownerEditedProposalJson;
    }

    public void SetServiceRequestId(long serviceRequestId)
    {
        if (serviceRequestId <= 0) throw new ArgumentOutOfRangeException(nameof(serviceRequestId));
        ServiceRequestId = serviceRequestId;
    }

    /// <summary>Eval and Train are mutually exclusive and final — no transition between them. Any other
    /// transition (including into/out of Withdrawn via this method) is allowed; <see cref="Withdraw"/> is the
    /// only way into Withdrawn and bypasses this guard since consent revocation is unconditional.</summary>
    public void SetLabelStatus(AssessmentExampleLabelStatus next)
    {
        var isEvalTrainSwap =
            (LabelStatus == AssessmentExampleLabelStatus.Eval && next == AssessmentExampleLabelStatus.Train) ||
            (LabelStatus == AssessmentExampleLabelStatus.Train && next == AssessmentExampleLabelStatus.Eval);
        if (isEvalTrainSwap)
            throw new InvalidOperationException("Eval and Train are mutually exclusive and final.");

        LabelStatus = next;
    }

    /// <summary>Consent revoked (decision 9): clears every text field and marks Withdrawn, unconditionally and
    /// regardless of the current <see cref="LabelStatus"/> — called in the same transaction as the revoke.</summary>
    public void Withdraw()
    {
        ProblemTextRedacted = string.Empty;
        VesselContextJson = "{}";
        ModelOutputJson = "{}";
        OwnerEditedProposalJson = null;
        ProviderFindingJson = null;
        LabelStatus = AssessmentExampleLabelStatus.Withdrawn;
    }
}
