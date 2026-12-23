using Aizen.Core.CQRS.Handler;
using Aizen.Modules.ServiceRequest.Application.Publication;
using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Core.Messagebus.Abstraction.Senders;
using Aizen.Modules.ServiceRequest.Abstraction.Enum;
using Aizen.Modules.ServiceRequest.Abstraction.Message;
using Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest;
using Aizen.Modules.ServiceRequest.Application.Mapping;
using Aizen.Modules.ServiceRequest.Application.Realtime;
using Aizen.Modules.ServiceRequest.Domain.Entities.ServiceRequest;
using Aizen.Modules.ServiceRequest.Domain.Interface.Repository;
using Aizen.Modules.ServiceRequest.Repository.Mapping;

namespace Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest;

[DocumentationInfo("Cancel service request command handler", "Cancels the service request and records status history.")]
public sealed class CancelServiceRequestCommandHandler : AizenCommandHandler<CancelServiceRequestCommand, CancelServiceRequestResponse>
{
    private readonly IServiceRequestRepository _repository;
    private readonly IAizenInfoAccessor _info;
    private readonly ServiceRequestRealtimePublisher _realtimePublisher;
    private readonly RequestPublication _publication;
    private readonly IAizenMessagePublisher _messagePublisher;

    public CancelServiceRequestCommandHandler(IServiceRequestRepository repository, IAizenInfoAccessor info, ServiceRequestRealtimePublisher realtimePublisher, IAizenMessagePublisher messagePublisher, RequestPublication publication)
    {
        _publication = publication;
        _repository = repository; _info = info; _realtimePublisher = realtimePublisher; _messagePublisher = messagePublisher;
    }

    public override async Task<CancelServiceRequestResponse?> Handle(CancelServiceRequestCommand request, CancellationToken cancellationToken)
    {
        var entity = await _repository.GetByIdAsync(request.ServiceRequestId, cancellationToken);
        var currentUserId = _info.UserInfoAccessor.UserInfo.UserId;

        // A mobile cancellation checks the same tracked row it is about to modify.
        // Do this before accessing order state or emitting any events.
        if (request.RequireOwner && (currentUserId <= 0 || entity is null || entity.OwnerUserId != currentUserId))
            throw new Aizen.Core.Infrastructure.Exception.AizenBusinessException("Service request not found.");

        if (entity is null)
            throw new InvalidOperationException($"ServiceRequest {request.ServiceRequestId} not found.");

        var previousStatus = entity.Status;

        // CargoDry supply v2 — cancellation rule: an order is owner-cancellable (full refund of the platform-collected
        // escrow via ServiceRequestCancelledConsumer) any time UP TO delivery/shipment. Once the provider has marked it
        // delivered, or a cargo order has shipped (or it is terminal), it is NO LONGER cancellable — the owner must use
        // the dispute path. This keeps refund vs dispute deterministic.
        if (entity.CargoDryProductCode is not null)
        {
            var noLongerCancellable =
                entity.DeliveredAtUtc is not null
                || entity.Status is ServiceRequestStatus.Shipped
                                  or ServiceRequestStatus.Completed
                                  or ServiceRequestStatus.Closed;
            if (noLongerCancellable)
                throw new Aizen.Core.Infrastructure.Exception.AizenBusinessException(
                    "This CargoDry order can no longer be cancelled (kit delivered / shipped). Please open a dispute.");
        }

        entity.Cancel(currentUserId, request.Request.Reason, request.Request.ReasonCode);

        // N-E — map the structured cancel reason to a Payment RefundReason so the refund flow allocates deterministically.
        var refundReason = ServiceRequestReasonRefundMap.ToRefundReason(request.Request.ReasonCode);

        var history = ServiceRequestStatusHistoryEntity.Create(
            entity.Id, previousStatus, ServiceRequestStatus.Cancelled,
            request.Request.Reason, currentUserId, ServiceRequestActorType.Owner);
        entity.AddStatusHistory(history);
        // GetByIdAsync tracks this aggregate. Let EF persist only changed properties and the new history.

        // The status refresh is best effort. For normal owner cancellations, don't
        // keep the write connection while waiting for the group and user broadcasts.
        // Preserve the existing CargoDry and back-office flows and the business event.
        if (request.RequireOwner && entity.CargoDryProductCode is null)
        {
            _publication.Stage(entity, currentUserId, ServiceRequestRealtimeEventType.ServiceRequestStatusChanged, announce: false);
        }
        else
        {
            await _realtimePublisher.PublishAsync(entity.Id, entity.RequestCode, entity.OwnerUserId, null,
                ServiceRequestRealtimeEventType.ServiceRequestStatusChanged,
                entity.ToDto(), currentUserId, ServiceRequestActorType.Owner, cancellationToken);
        }

        await _messagePublisher.PublishAsync(new ServiceRequestCancelledMessage
        {
            ServiceRequestId = entity.Id,
            RequestCode = entity.RequestCode,
            LocationCityCode = entity.LocationCityCode,
            CancelledByUserId = currentUserId,
            CancelledAtUtc = entity.CancelledAt,
            RefundReasonCode = (int)refundReason,
            CancellationReason = request.Request.Reason,
            // Wave 4A — enrichment for the CARGODRY_SUPPLY cancel notification (owner + assigned provider + admin feed).
            OwnerUserId = entity.OwnerUserId,
            ServiceCategoryCode = entity.ServiceCategoryCode,
            CargoDryProductCode = entity.CargoDryProductCode,
            AssignedProviderProfileId = entity.Assignment?.ProviderProfileId,
        }, cancellationToken);

        // BE_WC4b — the CONVERSATION_CLOSED System message is produced solely by the Messaging WC1 lifecycle consumer
        // (from the ServiceRequestCancelledMessage above). The SR module no longer writes sr.Messages.

        return new CancelServiceRequestResponse(entity.Id);
    }
}
