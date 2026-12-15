using FluentValidation;

namespace Aizen.Modules.MarineIntelligence.Application.Query.Consent.GetAiConsent;

public sealed class GetAiConsentQueryValidator : AbstractValidator<GetAiConsentQuery>
{
    public GetAiConsentQueryValidator()
    {
        RuleFor(x => x.UserId).GreaterThan(0);
    }
}
