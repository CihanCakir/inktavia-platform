using Aizen.Core.CQRS.Handler;
using Aizen.Core.Messagebus.Abstraction.Senders;
using Aizen.Modules.ServiceRequest.Abstraction.Constants;
using Aizen.Modules.ServiceRequest.Abstraction.Enum;
using Aizen.Modules.ServiceRequest.Abstraction.Message;
using Aizen.Modules.ServiceRequest.Abstraction.RemoteCall;
using Aizen.Modules.ServiceRequest.Abstraction.RemoteCall.Requests;
using Aizen.Modules.ServiceRequest.Application.Realtime;
using Aizen.Modules.ServiceRequest.Domain.Entities.ServiceRequest;
using Aizen.Modules.ServiceRequest.Domain.Interface.Repository;
using Aizen.Modules.ServiceRequest.Repository.Mapping;
using Aizen.Modules.ServiceRequest.Repository.Persistence;
using System.Net;

namespace Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest.CreateMarineIntelligenceServiceRequest;

public sealed class CreateMarineIntelligenceServiceRequestCommandHandler
    : AizenCommandHandler<CreateMarineIntelligenceServiceRequestCommand, CreateMarineIntelligenceServiceRequestResult>
{
    private readonly IServiceRequestRepository _repository;
    private readonly ServiceRequestDbContext _db;
    private readonly IServiceRequestVesselRemoteCall _vessel;
    private readonly IServiceRequestReferenceDataRemoteCall _referenceData;
    private readonly ServiceRequestRealtimePublisher _realtimePublisher;
    private readonly IAizenMessagePublisher _messagePublisher;

    public CreateMarineIntelligenceServiceRequestCommandHandler(
        IServiceRequestRepository repository, ServiceRequestDbContext db, IServiceRequestVesselRemoteCall vessel,
        IServiceRequestReferenceDataRemoteCall referenceData, ServiceRequestRealtimePublisher realtimePublisher,
        IAizenMessagePublisher messagePublisher)
    {
        _repository = repository;
        _db = db;
        _vessel = vessel;
        _referenceData = referenceData;
        _realtimePublisher = realtimePublisher;
        _messagePublisher = messagePublisher;
    }

    public override async Task<CreateMarineIntelligenceServiceRequestResult?> Handle(
        CreateMarineIntelligenceServiceRequestCommand request, CancellationToken ct)
    {
        // Decision 5 — defence in depth: independently reject CARGODRY_SUPPLY here too, even though mi's own
        // catalog already excludes it. The request shape has no items/prices field at all, so that half of
        // decision 5 is already satisfied by the contract itself.
        if (string.Equals(request.ServiceCategoryCode, ServiceRequestServiceCategoryCodes.CargoDrySupply, StringComparison.OrdinalIgnoreCase))
            return new CreateMarineIntelligenceServiceRequestResult(
                CreateMarineIntelligenceServiceRequestOutcome.ValidationFailed, null, null, "category-not-allowed");

        // Decision 6 — idempotent replay: the same key returns the existing row, finishing an interrupted
        // publish if needed, never creating or publishing a second time.
        var existing = await _repository.GetByExternalIdempotencyKeyAsync(request.IdempotencyKey, ct);
        if (existing is not null)
        {
            if (existing.Status == ServiceRequestStatus.Draft)
                await PublishAsync(existing, request.OwnerUserId, ct);

            return new CreateMarineIntelligenceServiceRequestResult(
                CreateMarineIntelligenceServiceRequestOutcome.Created, existing.Id, existing.Status.ToString(), null);
        }

        // Ownership (investigate step 3): the vessel must belong to OwnerUserId. Unreachable/5xx is never
        // treated as "allowed" — it is a retryable unknown outcome on the caller's side, not a 404.
        bool owned;
        try
        {
            var ownershipResponse = await _vessel.CheckOwnershipAsync(
                new VesselOwnershipCheckRemoteCallRequest(request.VesselId, request.OwnerUserId), ct);
            if (ownershipResponse.StatusCode == HttpStatusCode.NotFound)
                return new CreateMarineIntelligenceServiceRequestResult(
                    CreateMarineIntelligenceServiceRequestOutcome.VesselNotOwned, null, null, "vessel-not-owned");
            owned = ownershipResponse.IsSuccessStatusCode;
        }
        catch (Exception)
        {
            owned = false;
        }
        if (!owned)
            return new CreateMarineIntelligenceServiceRequestResult(
                CreateMarineIntelligenceServiceRequestOutcome.VesselCheckUnavailable, null, null, "vessel-check-unavailable");

        if (!string.IsNullOrWhiteSpace(request.LocationCityCode))
        {
            var cityResult = await _referenceData.GetCity("TR", request.LocationCityCode);
            if (cityResult.Body is null || !cityResult.Body.IsActive)
                return new CreateMarineIntelligenceServiceRequestResult(
                    CreateMarineIntelligenceServiceRequestOutcome.ValidationFailed, null, null, "location-city-invalid");
        }

        if (!Enum.TryParse<ServiceRequestPriority>(request.Priority, out var priority))
            return new CreateMarineIntelligenceServiceRequestResult(
                CreateMarineIntelligenceServiceRequestOutcome.ValidationFailed, null, null, "priority-invalid");

        var requestCode = $"SR{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        var entity = ServiceRequestEntity.Create(
            requestCode, request.OwnerUserId, request.VesselId, request.ServiceCategoryCode, null,
            request.Title, request.Description, priority, null, null,
            null, request.LocationCityCode, request.LocationMarinaName, null, null, null, null);
        entity.SetExternalIdempotency(request.IdempotencyKey, "marine-intelligence", request.SourceRunId);

        await _repository.AddAsync(entity, ct);
        entity.AddStatusHistory(ServiceRequestStatusHistoryEntity.Create(
            entity.Id, ServiceRequestStatus.Draft, ServiceRequestStatus.Draft,
            "Created via MarineIntelligence agent approval", request.OwnerUserId, ServiceRequestActorType.Owner));

        // Flush now so the SR id exists before publish (same pattern as the owner create path's inline
        // CargoDry-supply publish).
        await _db.SaveChangesAsync(ct);

        await PublishAsync(entity, request.OwnerUserId, ct);

        return new CreateMarineIntelligenceServiceRequestResult(
            CreateMarineIntelligenceServiceRequestOutcome.Created, entity.Id, entity.Status.ToString(), null);
    }

    private async Task PublishAsync(ServiceRequestEntity entity, long ownerUserId, CancellationToken ct)
    {
        var prevStatus = entity.Status;
        entity.Publish();
        entity.AddStatusHistory(ServiceRequestStatusHistoryEntity.Create(
            entity.Id, prevStatus, entity.Status, "Service request published (MarineIntelligence agent approval)",
            ownerUserId, ServiceRequestActorType.Owner));
        _repository.Update(entity);

        await _realtimePublisher.PublishAsync(
            entity.Id, entity.RequestCode, entity.OwnerUserId, null,
            ServiceRequestRealtimeEventType.ServiceRequestStatusChanged,
            entity.ToDto(), ownerUserId, ServiceRequestActorType.Owner, ct);

        await _messagePublisher.PublishAsync(new ServiceRequestPublishedMessage
        {
            ServiceRequestId = entity.Id,
            RequestCode = entity.RequestCode,
            Title = entity.Title,
            OwnerUserId = entity.OwnerUserId,
            ServiceCategoryCode = entity.ServiceCategoryCode,
            Priority = entity.Priority,
            LocationCityCode = entity.LocationCityCode,
            LocationCountryCode = entity.LocationCountryCode,
            LocationMarinaName = entity.LocationMarinaName,
            RequestedStartDate = entity.RequestedStartDate,
        }, ct);
    }
}
