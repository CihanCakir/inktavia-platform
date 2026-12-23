using Aizen.Core.CQRS.Handler;
using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Modules.ServiceRequest.Domain.Entities.ServiceRequest;
using Aizen.Modules.ServiceRequest.Application.Publication;
using Aizen.Modules.ServiceRequest.Abstraction.Enum;
using Aizen.Modules.ServiceRequest.Abstraction.RemoteCall;
using Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest;
using Aizen.Modules.ServiceRequest.Domain.Interface.Repository;
using Aizen.Modules.ServiceRequest.Repository.Mapping;

namespace Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest;

[DocumentationInfo("Publish service request command handler", "Transitions a draft service request to Open, pushes the realtime event, and announces it on the bus so providers can be told.")]
public sealed class PublishServiceRequestCommandHandler : AizenCommandHandler<PublishServiceRequestCommand, UpdateServiceRequestResponse>
{
    private readonly IServiceRequestRepository _repository;
    private readonly IAizenInfoAccessor _info;
    private readonly RequestPublication _publication;
    private readonly IServiceRequestReferenceDataRemoteCall _referenceData;

    public PublishServiceRequestCommandHandler(
        IServiceRequestRepository repository,
        IAizenInfoAccessor info,
        RequestPublication publication,
        IServiceRequestReferenceDataRemoteCall referenceData)
    {
        _repository = repository;
        _info = info;
        _publication = publication;
        _referenceData = referenceData;
    }

    public override async Task<UpdateServiceRequestResponse?> Handle(PublishServiceRequestCommand request, CancellationToken cancellationToken)
    {
        request.Timing?.EnterHandler();
        var entity = await _repository.GetByIdAsync(request.ServiceRequestId, cancellationToken)
            ?? throw new InvalidOperationException($"ServiceRequest {request.ServiceRequestId} not found.");

        if (!string.IsNullOrWhiteSpace(entity.LocationCityCode))
        {
            var countryCode = entity.LocationCountryCode ?? "TR";
            // Revalidate if the row changed or a caller bypassed the pipeline.
            if (request.ValidatedLocation != (countryCode, entity.LocationCityCode))
                await CreateCityPreflight.ValidateAsync(_referenceData, countryCode, entity.LocationCityCode);
        }

        request.Timing?.EndValidation();
        var prevStatus = entity.Status;
        entity.Publish();
        var currentUserId = _info.UserInfoAccessor.UserInfo.UserId;
        // QA4 — record the publish transition (→ Open) so the SR timeline reflects the real lifecycle.
        entity.AddStatusHistory(ServiceRequestStatusHistoryEntity.Create(
            entity.Id, prevStatus, entity.Status, "Service request published", currentUserId, ServiceRequestActorType.Owner));
        // GetByIdAsync tracks this aggregate. Let EF persist only changed properties and the new history.
        _publication.Stage(entity, currentUserId, ServiceRequestRealtimeEventType.ServiceRequestStatusChanged, true);

        request.Timing?.EndHandler();
        return new UpdateServiceRequestResponse(entity.ToDto());
    }
}
