namespace Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall.Responses;

/// <summary>The created (or, on idempotent replay, the already-existing) service request's id + status.</summary>
public sealed record CreateMarineIntelligenceServiceRequestRemoteCallResponse(long ServiceRequestId, string Status);
