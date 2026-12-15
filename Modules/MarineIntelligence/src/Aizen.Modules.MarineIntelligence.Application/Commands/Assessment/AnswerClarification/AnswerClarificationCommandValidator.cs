using FluentValidation;

namespace Aizen.Modules.MarineIntelligence.Application.Commands.Assessment.AnswerClarification;

public sealed class AnswerClarificationCommandValidator : AbstractValidator<AnswerClarificationCommand>
{
    public AnswerClarificationCommandValidator()
    {
        RuleFor(x => x.OwnerUserId).GreaterThan(0);
        RuleFor(x => x.RunId).GreaterThan(0);
        RuleFor(x => x.Answers)
            .NotEmpty()
            .Must(a => a.Count <= 3).WithMessage("At most 3 answers.");
        RuleForEach(x => x.Answers).NotEmpty().MaximumLength(500);
    }
}
