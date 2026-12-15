namespace Aizen.Modules.ServiceRequest.Abstraction.Request.ServiceRequest;

/// <summary>marine-intelligence/05 decision 6 — the internal create endpoint's body. Deliberately has no items,
/// prices, or CargoDry product code field — decision 5's defence in depth starts with this contract shape.
/// <see cref="OwnerUserId"/> is taken from the body only on this internal route (never from an asserted
/// identity) — the caller authenticates with a shared secret, not a user token.</summary>
public sealed record CreateMarineIntelligenceServiceRequestRequest(
    long OwnerUserId,
    long VesselId,
    string ServiceCategoryCode,
    string Title,
    string? Description,
    string Priority,
    string? LocationCityCode,
    string? LocationMarinaName,
    Guid IdempotencyKey,
    long SourceRunId);
