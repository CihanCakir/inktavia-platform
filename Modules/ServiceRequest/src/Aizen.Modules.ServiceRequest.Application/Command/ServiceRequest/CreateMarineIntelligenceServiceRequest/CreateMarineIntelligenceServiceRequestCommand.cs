using Aizen.Core.CQRS.Message;

namespace Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest.CreateMarineIntelligenceServiceRequest;

/// <summary>
/// marine-intelligence/05 decision 6 — the internal create endpoint's own command. Deliberately NOT the public
/// <c>CreateServiceRequestCommand</c>: that one reads the acting owner from <c>IAizenInfoAccessor</c>, which is
/// empty for this caller (a background job, no HTTP user context) — <see cref="OwnerUserId"/> here comes from
/// the request body instead. Builds through the same domain path (<c>ServiceRequestEntity.Create</c> +
/// <c>Publish</c>, the same status-history and realtime/bus conventions) as the owner-facing create+publish.
/// </summary>
public sealed class CreateMarineIntelligenceServiceRequestCommand : AizenCommand<CreateMarineIntelligenceServiceRequestResult>
{
    public long OwnerUserId { get; }
    public long VesselId { get; }
    public string ServiceCategoryCode { get; }
    public string Title { get; }
    public string? Description { get; }
    public string Priority { get; }
    public string? LocationCityCode { get; }
    public string? LocationMarinaName { get; }
    public Guid IdempotencyKey { get; }
    public long SourceRunId { get; }

    public CreateMarineIntelligenceServiceRequestCommand(
        long ownerUserId, long vesselId, string serviceCategoryCode, string title, string? description,
        string priority, string? locationCityCode, string? locationMarinaName, Guid idempotencyKey, long sourceRunId)
    {
        OwnerUserId = ownerUserId;
        VesselId = vesselId;
        ServiceCategoryCode = serviceCategoryCode;
        Title = title;
        Description = description;
        Priority = priority;
        LocationCityCode = locationCityCode;
        LocationMarinaName = locationMarinaName;
        IdempotencyKey = idempotencyKey;
        SourceRunId = sourceRunId;
    }
}

public enum CreateMarineIntelligenceServiceRequestOutcome
{
    /// <summary>2xx — created (or, on idempotent replay, already existed).</summary>
    Created,
    /// <summary>404 — the vessel does not exist, or is not owned by <see cref="CreateMarineIntelligenceServiceRequestCommand.OwnerUserId"/>.</summary>
    VesselNotOwned,
    /// <summary>422 — a definite validation failure (see <see cref="CreateMarineIntelligenceServiceRequestResult.ErrorCode"/>).</summary>
    ValidationFailed,
    /// <summary>503 — the vessel-ownership check itself could not be reached (timeout/5xx/network). Never
    /// treated as "allowed".</summary>
    VesselCheckUnavailable,
}

public sealed record CreateMarineIntelligenceServiceRequestResult(
    CreateMarineIntelligenceServiceRequestOutcome Outcome, long? ServiceRequestId, string? Status, string? ErrorCode);
