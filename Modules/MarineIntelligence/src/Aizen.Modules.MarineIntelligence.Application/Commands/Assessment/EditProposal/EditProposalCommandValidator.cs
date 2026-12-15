using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Assessment;
using FluentValidation;

namespace Aizen.Modules.MarineIntelligence.Application.Commands.Assessment.EditProposal;

public sealed class EditProposalCommandValidator : AbstractValidator<EditProposalCommand>
{
    public EditProposalCommandValidator(IServiceCategoryCatalog categories)
    {
        RuleFor(x => x.OwnerUserId).GreaterThan(0);
        RuleFor(x => x.RunId).GreaterThan(0);
        RuleFor(x => x.Title).NotEmpty().MaximumLength(AssessmentProposal.TitleMaxLength);
        RuleFor(x => x.Description).MaximumLength(AssessmentProposal.DescriptionMaxLength);
        RuleFor(x => x.Priority).Must(p => Enum.TryParse<AssessmentPriority>(p, out _))
            .WithMessage("Priority must be Low, Normal, High, Urgent or Emergency.");
        RuleFor(x => x.ServiceCategoryCode)
            .NotEmpty()
            .MustAsync(async (code, ct) => (await categories.GetValidCodesAsync(ct)).Contains(code))
            .WithMessage("ServiceCategoryCode is not in the allowed list.");
    }
}
