using FluentValidation;

namespace Aizen.Modules.ServiceRequest.Application.Query.ServiceRequest.GetServiceRequestReleaseEligibility;

public sealed class GetServiceRequestReleaseEligibilityQueryValidator
    : AbstractValidator<GetServiceRequestReleaseEligibilityQuery>
{
    public GetServiceRequestReleaseEligibilityQueryValidator()
    {
        RuleFor(x => x.ServiceRequestIds)
            .NotEmpty().WithMessage("ServiceRequestIds must not be empty.")
            .Must(ids => ids.Count <= 100).WithMessage("ServiceRequestIds must not exceed 100 ids.")
            .Must(ids => ids.All(id => id > 0)).WithMessage("ServiceRequestIds must all be positive values.")
            .Must(ids => ids.Distinct().Count() == ids.Count).WithMessage("ServiceRequestIds must not contain duplicates.");
    }
}
