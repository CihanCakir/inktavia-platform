using Aizen.Core.CQRS.Message;

namespace Aizen.Modules.MarineIntelligence.Application.Commands.Consent.SetAiConsent;

/// <summary>Decision 9: granting requires a version; revoking withdraws every one of this owner's existing
/// examples (text fields cleared, status Withdrawn) in the same transaction.</summary>
public sealed class SetAiConsentCommand : AizenCommand<SetAiConsentResponse>
{
    public long UserId { get; }
    public bool Granted { get; }
    public string? ConsentTextVersion { get; }

    public SetAiConsentCommand(long userId, bool granted, string? consentTextVersion)
    {
        UserId = userId;
        Granted = granted;
        ConsentTextVersion = consentTextVersion;
    }
}

public sealed record SetAiConsentResponse(bool Granted, string? ConsentTextVersion);
