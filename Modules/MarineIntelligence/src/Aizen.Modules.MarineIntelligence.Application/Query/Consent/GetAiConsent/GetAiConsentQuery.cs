using Aizen.Core.CQRS.Message;

namespace Aizen.Modules.MarineIntelligence.Application.Query.Consent.GetAiConsent;

public sealed class GetAiConsentQuery : AizenQuery<GetAiConsentResponse>
{
    public long UserId { get; }

    public GetAiConsentQuery(long userId)
    {
        UserId = userId;
    }
}

/// <summary>No consent row yet looks exactly like an explicit "not granted" — both report <c>Granted = false</c>
/// with null version/timestamps.</summary>
public sealed record GetAiConsentResponse(bool Granted, string? ConsentTextVersion, DateTime? GrantedAtUtc, DateTime? RevokedAtUtc);
