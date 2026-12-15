namespace Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall.Requests;

/// <summary>marine-intelligence/05, decision 6 — the exact body the SR internal create endpoint expects. Built
/// only from the stored, owner-approved proposal + run; never from model output.</summary>
public sealed record CreateMarineIntelligenceServiceRequestRemoteCallRequest(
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
