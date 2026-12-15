using FluentValidation;

namespace Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest.CreateMarineIntelligenceServiceRequest;

public sealed class CreateMarineIntelligenceServiceRequestCommandValidator
    : AbstractValidator<CreateMarineIntelligenceServiceRequestCommand>
{
    public CreateMarineIntelligenceServiceRequestCommandValidator()
    {
        RuleFor(x => x.OwnerUserId).GreaterThan(0);
        RuleFor(x => x.VesselId).GreaterThan(0);
        RuleFor(x => x.ServiceCategoryCode).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Title).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Description).MaximumLength(4000);
        RuleFor(x => x.Priority).NotEmpty();
        RuleFor(x => x.LocationCityCode).MaximumLength(50);
        RuleFor(x => x.LocationMarinaName).MaximumLength(200);
        RuleFor(x => x.IdempotencyKey).NotEqual(Guid.Empty);
        RuleFor(x => x.SourceRunId).GreaterThan(0);
    }
}
