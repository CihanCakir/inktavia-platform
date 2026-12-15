namespace Aizen.Modules.Vessel.Abstraction.Request.ServiceRequest;

/// <summary>marine-intelligence/05 decision 6 (via ServiceRequest's internal create endpoint) — the narrow
/// ownership-only check. No vessel data in the response; 204 allowed, 404 otherwise.</summary>
public sealed record VesselOwnershipCheckRequest(long VesselId, long UserId);
