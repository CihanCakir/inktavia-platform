namespace Aizen.Modules.ServiceRequest.Abstraction.RemoteCall.Requests;

/// <summary>Local copy of Vessel's internal ownership-check request shape (cross-module boundary: SR never
/// references Vessel.Abstraction directly).</summary>
public sealed record VesselOwnershipCheckRemoteCallRequest(long VesselId, long UserId);
