using Aizen.Modules.MarineIntelligence.Application.Assessment;
using FluentValidation;

namespace Aizen.Modules.MarineIntelligence.Application.Commands.Assessment.StartAssessment;

public sealed class StartAssessmentCommandValidator : AbstractValidator<StartAssessmentCommand>
{
    public StartAssessmentCommandValidator()
    {
        RuleFor(x => x.OwnerUserId).GreaterThan(0);
        RuleFor(x => x.VesselId).GreaterThan(0);
        RuleFor(x => x.ProblemText).NotEmpty().Length(10, 2000);
        RuleFor(x => x.Language!)
            .Must(AssessmentLanguages.Supported.Contains)
            .When(x => x.Language is not null)
            .WithMessage("Language must be tr, en or ar.");
    }
}
