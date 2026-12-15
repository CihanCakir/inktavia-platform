using Aizen.Core.CQRS.Handler;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Consent;
using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.MarineIntelligence.Application.Commands.Consent.SetAiConsent;

public sealed class SetAiConsentCommandHandler : AizenCommandHandler<SetAiConsentCommand, SetAiConsentResponse>
{
    private readonly MarineIntelligenceDbContext _db;
    private readonly TimeProvider _timeProvider;

    public SetAiConsentCommandHandler(MarineIntelligenceDbContext db, TimeProvider timeProvider)
    {
        _db = db;
        _timeProvider = timeProvider;
    }

    public override async Task<SetAiConsentResponse?> Handle(SetAiConsentCommand request, CancellationToken ct)
    {
        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var consent = await _db.AiTrainingConsents.FirstOrDefaultAsync(x => x.UserId == request.UserId, ct);
        if (consent is null)
        {
            consent = AiTrainingConsentEntity.CreateUngranted(request.UserId);
            await _db.AiTrainingConsents.AddAsync(consent, ct);
        }

        if (request.Granted)
        {
            consent.Grant(request.ConsentTextVersion!, utcNow);
        }
        else
        {
            consent.Revoke(utcNow);

            // Decision 9 — revoking withdraws every one of this owner's examples, same transaction.
            var examples = await _db.AssessmentExamples.Where(x => x.OwnerUserId == request.UserId).ToListAsync(ct);
            foreach (var example in examples) example.Withdraw();
        }

        return new SetAiConsentResponse(consent.Granted, consent.ConsentTextVersion);
    }
}
