using FluentValidation;

namespace Aizen.Modules.MarineIntelligence.Application.Query.Assessment.GetAssessment;

public sealed class GetAssessmentQueryValidator : AbstractValidator<GetAssessmentQuery>
{
    public GetAssessmentQueryValidator()
    {
        RuleFor(x => x.OwnerUserId).GreaterThan(0);
        RuleFor(x => x.RunId).GreaterThan(0);
    }
}
