using FluentValidation;

namespace Aizen.Modules.Vessel.Application.Query.Vessel.GetVesselOwnership;

public sealed class GetVesselOwnershipQueryValidator : AbstractValidator<GetVesselOwnershipQuery>
{
    public GetVesselOwnershipQueryValidator()
    {
        RuleFor(x => x.VesselId).GreaterThan(0);
        RuleFor(x => x.UserId).GreaterThan(0);
    }
}
