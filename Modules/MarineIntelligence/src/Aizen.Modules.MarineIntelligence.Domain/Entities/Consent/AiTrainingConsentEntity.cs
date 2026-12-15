using Aizen.Core.Domain;

namespace Aizen.Modules.MarineIntelligence.Domain.Entities.Consent;

/// <summary>
/// One owner's AI-training consent (decision 9, Semantic/08 §4.1). One row per <see cref="UserId"/>. Consent is
/// versioned — the actual wording lives outside this spec (owner/legal decision).
/// </summary>
[DocumentationInfo("AI training consent entity", "Per-owner consent to capture assessment examples for training/eval.")]
[NoMessagebusSync]
public sealed class AiTrainingConsentEntity : AizenEntityWithAudit
{
    private AiTrainingConsentEntity() { }

    public long UserId { get; private set; }
    public bool Granted { get; private set; }
    public string? ConsentTextVersion { get; private set; }
    public DateTime? GrantedAtUtc { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }

    public static AiTrainingConsentEntity CreateUngranted(long userId)
    {
        if (userId <= 0) throw new ArgumentOutOfRangeException(nameof(userId));
        return new AiTrainingConsentEntity { UserId = userId, Granted = false, IsActive = true };
    }

    public void Grant(string consentTextVersion, DateTime utcNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(consentTextVersion);
        Granted = true;
        ConsentTextVersion = consentTextVersion;
        GrantedAtUtc = utcNow;
        RevokedAtUtc = null;
    }

    public void Revoke(DateTime utcNow)
    {
        Granted = false;
        RevokedAtUtc = utcNow;
    }
}
