using Aizen.Core.CQRS.Handler;
using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.MarineIntelligence.Application.Query.Consent.GetAiConsent;

public sealed class GetAiConsentQueryHandler : AizenQueryHandler<GetAiConsentQuery, GetAiConsentResponse>
{
    private readonly MarineIntelligenceDbContext _db;

    public GetAiConsentQueryHandler(MarineIntelligenceDbContext db)
    {
        _db = db;
    }

    public override async Task<GetAiConsentResponse?> Handle(GetAiConsentQuery request, CancellationToken ct)
    {
        var consent = await _db.AiTrainingConsents.AsNoTracking()
            .FirstOrDefaultAsync(x => x.UserId == request.UserId, ct);

        return consent is null
            ? new GetAiConsentResponse(false, null, null, null)
            : new GetAiConsentResponse(consent.Granted, consent.ConsentTextVersion, consent.GrantedAtUtc, consent.RevokedAtUtc);
    }
}
