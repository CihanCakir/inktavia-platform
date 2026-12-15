using FluentValidation;

namespace Aizen.Modules.MarineIntelligence.Application.Commands.Consent.SetAiConsent;

public sealed class SetAiConsentCommandValidator : AbstractValidator<SetAiConsentCommand>
{
    public SetAiConsentCommandValidator()
    {
        RuleFor(x => x.UserId).GreaterThan(0);
        RuleFor(x => x.ConsentTextVersion)
            .NotEmpty()
            .When(x => x.Granted)
            .WithMessage("ConsentTextVersion is required when granting consent.");
    }
}
