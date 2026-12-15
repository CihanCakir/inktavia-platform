using FluentValidation;

namespace Aizen.Modules.Vessel.Application.Query.Vessel.GetVesselAgentContext;

public sealed class GetVesselAgentContextQueryValidator : AbstractValidator<GetVesselAgentContextQuery>
{
    public GetVesselAgentContextQueryValidator()
    {
        RuleFor(x => x.VesselId).GreaterThan(0);
        RuleFor(x => x.UserId).GreaterThan(0);
    }
}
