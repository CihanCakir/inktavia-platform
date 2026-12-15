using Aizen.Core.Domain;
using Aizen.Modules.ServiceRequest.Abstraction.Enum;
using Aizen.Modules.ServiceRequest.Domain.Entities.Assignment;
using Aizen.Modules.ServiceRequest.Domain.Entities.Completion;
using Aizen.Modules.ServiceRequest.Domain.Entities.Conversation;
using Aizen.Modules.ServiceRequest.Domain.Entities.Dispute;
using Aizen.Modules.ServiceRequest.Domain.Entities.Offer;
using Aizen.Modules.ServiceRequest.Domain.Entities.WorkPhase;

namespace Aizen.Modules.ServiceRequest.Domain.Entities.ServiceRequest;

[DocumentationInfo("ServiceRequest entity", "Root aggregate representing a marine service request from a boat owner.")]
public sealed class ServiceRequestEntity : AizenEntityWithAudit
{
    public string RequestCode { get; private set; } = default!;
    public long OwnerUserId { get; private set; }
    public long VesselId { get; private set; }
    public string ServiceCategoryCode { get; private set; } = default!;
    public string? ServiceTypeCode { get; private set; }
    public string Title { get; private set; } = default!;
    public string? Description { get; private set; }
    public ServiceRequestStatus Status { get; private set; }
    public ServiceRequestPriority Priority { get; private set; }
    public DateTime? RequestedStartDate { get; private set; }
    public DateTime? RequestedEndDate { get; private set; }
    public string? LocationCountryCode { get; private set; }
    public string? LocationCityCode { get; private set; }
    public string? LocationMarinaName { get; private set; }
    public decimal? LocationLatitude { get; private set; }
    public decimal? LocationLongitude { get; private set; }
    public string? OwnerNotes { get; private set; }

    /// <summary>
    /// CargoDry supply flow (additive): the requested CargoDry product code, set ONLY when
    /// <see cref="ServiceCategoryCode"/> == "CARGODRY_SUPPLY". Null for every other category.
    /// Carries the product identity from create → provider accept (pins retail price) → kit-activation
    /// correlation (release escrow + attribution). Uppercased on set to match product code storage.
    /// </summary>
    public string? CargoDryProductCode { get; private set; }

    public DateTime? ExpiresAt { get; private set; }
    public DateTime? CancelledAt { get; private set; }
    /// <summary>Free-text cancel note (N-E: the ReasonNote; the structured reason lives in <see cref="CancelReasonCode"/>).</summary>
    public string? CancelReason { get; private set; }
    /// <summary>N-E structured cancel reason. Null for rows cancelled before the taxonomy existed (backfilled to Other).</summary>
    public ServiceRequestCancelReason? CancelReasonCode { get; private set; }
    public long? CancelledByUserId { get; private set; }

    public string? Category { get; private set; }
    public string? VesselName { get; private set; }
    public string? RequestedByEmail { get; private set; }
    public string? AssignedProviderName { get; private set; }
    public DateTimeOffset? DisputedAt { get; private set; }
    public string? DisputeReason { get; private set; }

    /// <summary>
    /// Payment module transaction ID created when offer is accepted (escrow held).
    /// Populated by AcceptServiceRequestOfferCommandHandler via IPaymentModuleRemoteCall.
    /// Required by ReleasePaymentCommandHandler to release escrow.
    /// </summary>
    public long? PaymentTransactionId { get; private set; }

    /// <summary>UTC timestamp when the request transitioned from Draft to Open. Idempotent: a republish does not overwrite.</summary>
    public DateTime? PublishedAt { get; private set; }

    /// <summary>UTC timestamp of the last owner content edit (UpdateProfile). Not set by publish, status change, or offer flows.</summary>
    public DateTime? ContentUpdatedAt { get; private set; }

    // ── marine-intelligence/05 — idempotent agent-created SRs (additive; null for every owner/provider-created SR) ──
    /// <summary>The caller's idempotency key (unique when set). A replay with the same key returns the existing
    /// row instead of creating a second one.</summary>
    public Guid? ExternalIdempotencyKey { get; private set; }
    /// <summary>Which internal caller created this SR, e.g. <c>"marine-intelligence"</c>. Null for the normal
    /// owner/provider-facing create path.</summary>
    public string? Source { get; private set; }
    /// <summary>The source caller's own correlation id (the MarineIntelligence run id). Opaque to this module.</summary>
    public long? SourceReference { get; private set; }

    // ── CargoDry supply v2 — order model (additive; meaningful only for CARGODRY_SUPPLY) ───────────────────────
    /// <summary>Deadline for a program provider to accept. Set at order creation (now + ProviderAcceptTimeoutHours).
    /// The accept-timeout sweep flips an un-accepted order to AwaitingShipment (cargo fallback) once past this.</summary>
    public DateTime? ProviderAcceptDeadlineUtc { get; private set; }
    /// <summary>Set when the provider marks the kit delivered (assigned path). Drives the delivered auto-complete window.</summary>
    public DateTime? DeliveredAtUtc { get; private set; }
    /// <summary>The kit the provider delivered (captured at mark-delivered). Used by auto-complete to accrue the sale
    /// attribution + commission for that kit when the owner never scans the QR within the window.</summary>
    public long? DeliveredKitId { get; private set; }
    /// <summary>Frozen deadline for auto-completion: set at mark-delivered (+DeliveredAutoCompleteHours) or at mark-shipped
    /// (+cargo ship-to-complete). The auto-complete sweep completes the order once past this. Frozen ⇒ config-change safe.</summary>
    public DateTime? AutoCompleteDeadlineUtc { get; private set; }
    /// <summary>Cargo path: set when admin marks the order shipped.</summary>
    public DateTime? ShippedAtUtc { get; private set; }
    /// <summary>Cargo path: carrier tracking code recorded at mark-shipped.</summary>
    public string? TrackingCode { get; private set; }
    /// <summary>Retail price charged into escrow at order creation (frozen). Used to recognize revenue at completion
    /// on both the provider and cargo paths (cargo has no offer to read it from).</summary>
    public decimal? CargoDryRetailAmount { get; private set; }
    public string? CargoDryRetailCurrency { get; private set; }

    private readonly List<ServiceRequestItemEntity> _items = new();
    public IReadOnlyCollection<ServiceRequestItemEntity> Items => _items.AsReadOnly();

    private readonly List<ServiceRequestStatusHistoryEntity> _statusHistory = new();
    public IReadOnlyCollection<ServiceRequestStatusHistoryEntity> StatusHistory => _statusHistory.AsReadOnly();

    private readonly List<ServiceRequestAttachmentEntity> _attachments = new();
    public IReadOnlyCollection<ServiceRequestAttachmentEntity> Attachments => _attachments.AsReadOnly();

    private readonly List<ServiceRequestMessageEntity> _messages = new();
    public IReadOnlyCollection<ServiceRequestMessageEntity> Messages => _messages.AsReadOnly();

    private readonly List<ServiceRequestOfferEntity> _offers = new();
    public IReadOnlyCollection<ServiceRequestOfferEntity> Offers => _offers.AsReadOnly();

    public ServiceRequestAssignmentEntity? Assignment { get; private set; }
    public ServiceRequestCompletionEntity? Completion { get; private set; }
    public ServiceRequestDisputeEntity? Dispute { get; private set; }

    private readonly List<WorkPhaseEntity> _workPhases = new();
    public IReadOnlyCollection<WorkPhaseEntity> WorkPhases => _workPhases.AsReadOnly();

    private readonly List<ServiceRequestConversationEntity> _conversations = new();
    public IReadOnlyCollection<ServiceRequestConversationEntity> Conversations => _conversations.AsReadOnly();

    public ServiceRequestEntity() { }

    public static ServiceRequestEntity Create(
        string requestCode,
        long ownerUserId,
        long vesselId,
        string serviceCategoryCode,
        string? serviceTypeCode,
        string title,
        string? description,
        ServiceRequestPriority priority,
        DateTime? requestedStartDate,
        DateTime? requestedEndDate,
        string? locationCountryCode,
        string? locationCityCode,
        string? locationMarinaName,
        decimal? locationLatitude,
        decimal? locationLongitude,
        string? ownerNotes,
        DateTime? expiresAt)
    {
        return new ServiceRequestEntity
        {
            RequestCode = requestCode,
            OwnerUserId = ownerUserId,
            VesselId = vesselId,
            ServiceCategoryCode = serviceCategoryCode.ToUpperInvariant(),
            ServiceTypeCode = serviceTypeCode?.ToUpperInvariant(),
            Title = title.Trim(),
            Description = description,
            Status = ServiceRequestStatus.Draft,
            Priority = priority,
            RequestedStartDate = requestedStartDate,
            RequestedEndDate = requestedEndDate,
            LocationCountryCode = locationCountryCode?.ToUpperInvariant(),
            LocationCityCode = locationCityCode?.ToUpperInvariant(),
            LocationMarinaName = locationMarinaName,
            LocationLatitude = locationLatitude,
            LocationLongitude = locationLongitude,
            OwnerNotes = ownerNotes,
            ExpiresAt = expiresAt,
            IsActive = true
        };
    }

    public void UpdateProfile(
        string title,
        string? description,
        string serviceCategoryCode,
        string? serviceTypeCode,
        ServiceRequestPriority priority,
        DateTime? requestedStartDate,
        DateTime? requestedEndDate,
        string? locationCountryCode,
        string? locationCityCode,
        string? locationMarinaName,
        decimal? locationLatitude,
        decimal? locationLongitude,
        string? ownerNotes,
        DateTime? expiresAt)
    {
        Title = title.Trim();
        Description = description;
        ServiceCategoryCode = serviceCategoryCode.ToUpperInvariant();
        ServiceTypeCode = serviceTypeCode?.ToUpperInvariant();
        Priority = priority;
        RequestedStartDate = requestedStartDate;
        RequestedEndDate = requestedEndDate;
        LocationCountryCode = locationCountryCode?.ToUpperInvariant();
        LocationCityCode = locationCityCode?.ToUpperInvariant();
        LocationMarinaName = locationMarinaName;
        LocationLatitude = locationLatitude;
        LocationLongitude = locationLongitude;
        OwnerNotes = ownerNotes;
        ExpiresAt = expiresAt;
        ContentUpdatedAt = DateTime.UtcNow;
    }

    public void ChangeStatus(ServiceRequestStatus newStatus) => Status = newStatus;

    public void Publish()
    {
        Status = ServiceRequestStatus.Open;
        PublishedAt ??= DateTime.UtcNow;
    }

    public void Cancel(long cancelledByUserId, string? reason, ServiceRequestCancelReason? reasonCode = null)
    {
        Status = ServiceRequestStatus.Cancelled;
        CancelledAt = DateTime.UtcNow;
        CancelReason = reason;
        CancelReasonCode = reasonCode;
        CancelledByUserId = cancelledByUserId;
        IsActive = false;
    }

    public void AddItem(ServiceRequestItemEntity item) => _items.Add(item);
    public void AddStatusHistory(ServiceRequestStatusHistoryEntity entry) => _statusHistory.Add(entry);
    public void AddAttachment(ServiceRequestAttachmentEntity attachment) => _attachments.Add(attachment);
    public void AddMessage(ServiceRequestMessageEntity message) => _messages.Add(message);
    public void AddOffer(ServiceRequestOfferEntity offer) => _offers.Add(offer);
    public void SetAssignment(ServiceRequestAssignmentEntity assignment) => Assignment = assignment;
    public void SetCompletion(ServiceRequestCompletionEntity completion) => Completion = completion;
    public void SetDispute(ServiceRequestDisputeEntity dispute) => Dispute = dispute;

    public void MarkCompleted(DateTimeOffset completedAt)
    {
        Status = ServiceRequestStatus.Completed;
    }

    public void MarkDisputed(string reason, DateTimeOffset disputedAt)
    {
        DisputedAt = disputedAt;
        DisputeReason = reason;
    }

    public void Assign(long providerId, string providerName)
    {
        AssignedProviderName = providerName;
        Status = ServiceRequestStatus.Assigned;
    }

    /// <summary>
    /// Stores the Payment module transaction ID after escrow is created.
    /// Called immediately after IPaymentModuleRemoteCall.CreateEscrowAsync succeeds.
    /// </summary>
    public void SetPaymentTransaction(long transactionId)
    {
        PaymentTransactionId = transactionId;
    }

    public void ReleasePayment()
    {
        Status = ServiceRequestStatus.Closed;
    }

    /// <summary>marine-intelligence/05 decision 6: stamps the idempotency identity at creation, so a replay with
    /// the same key can be recognized by the caller without a second SR or a second publish.</summary>
    public void SetExternalIdempotency(Guid idempotencyKey, string source, long sourceReference)
    {
        if (idempotencyKey == Guid.Empty) throw new ArgumentException("Idempotency key is required.", nameof(idempotencyKey));
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        if (sourceReference <= 0) throw new ArgumentOutOfRangeException(nameof(sourceReference));

        ExternalIdempotencyKey = idempotencyKey;
        Source = source;
        SourceReference = sourceReference;
    }

    /// <summary>CargoDry supply flow: pins the requested product code. Uppercased; only meaningful for CARGODRY_SUPPLY.</summary>
    public void SetCargoDryProductCode(string? productCode)
        => CargoDryProductCode = string.IsNullOrWhiteSpace(productCode) ? null : productCode.Trim().ToUpperInvariant();

    // ── CargoDry supply v2 — order-model transitions ───────────────────────────────────────────────────────────
    /// <summary>Order creation: freeze the retail amount charged (for revenue recognition at completion).</summary>
    public void SetCargoDryRetail(decimal amount, string currencyCode)
    {
        CargoDryRetailAmount = amount;
        CargoDryRetailCurrency = currencyCode?.ToUpperInvariant();
    }

    /// <summary>Order creation: freeze the provider-accept deadline.</summary>
    public void SetProviderAcceptDeadline(DateTime deadlineUtc) => ProviderAcceptDeadlineUtc = deadlineUtc;

    /// <summary>Cargo fallback: no provider accepted within the window → leave the provider pool permanently.
    /// Guarded: only from Open (deterministic winner vs a concurrent provider accept).</summary>
    public void MoveToAwaitingShipment()
    {
        if (Status != ServiceRequestStatus.Open && Status != ServiceRequestStatus.WaitingForOffer && Status != ServiceRequestStatus.OfferReceived)
            throw new InvalidOperationException($"CargoDry order can only fall back to cargo from an open state (was {Status}).");
        Status = ServiceRequestStatus.AwaitingShipment;
    }

    /// <summary>Cargo path: admin marks the order shipped with a tracking code (+ optional shipped kit) + freezes the auto-complete deadline.</summary>
    public void MarkCargoShipped(string trackingCode, DateTime shippedAtUtc, DateTime autoCompleteDeadlineUtc, long? shippedKitId = null)
    {
        if (Status != ServiceRequestStatus.AwaitingShipment)
            throw new InvalidOperationException($"Only an AwaitingShipment order can be marked shipped (was {Status}).");
        TrackingCode = trackingCode;
        ShippedAtUtc = shippedAtUtc;
        AutoCompleteDeadlineUtc = autoCompleteDeadlineUtc;
        if (shippedKitId is > 0) DeliveredKitId = shippedKitId; // fulfilment kit (optional for cargo)
        Status = ServiceRequestStatus.Shipped;
    }

    /// <summary>Assigned path: provider marks the kit delivered (capturing which kit) + freezes the auto-complete deadline.</summary>
    public void MarkDelivered(long deliveredKitId, DateTime deliveredAtUtc, DateTime autoCompleteDeadlineUtc)
    {
        if (Status != ServiceRequestStatus.Assigned)
            throw new InvalidOperationException($"Only an Assigned CargoDry order can be marked delivered (was {Status}).");
        if (DeliveredAtUtc is not null)
            throw new InvalidOperationException("This CargoDry order is already marked delivered.");
        DeliveredKitId = deliveredKitId;
        DeliveredAtUtc = deliveredAtUtc;
        AutoCompleteDeadlineUtc = autoCompleteDeadlineUtc;
    }

    public void UpdateCategory(string? category) => Category = category;
    public void UpdateDenormalized(string? vesselName, string? requestedByEmail) { VesselName = vesselName; RequestedByEmail = requestedByEmail; }
    public void AddWorkPhase(WorkPhaseEntity phase) => _workPhases.Add(phase);
    public void AddConversation(ServiceRequestConversationEntity conversation) => _conversations.Add(conversation);
}
