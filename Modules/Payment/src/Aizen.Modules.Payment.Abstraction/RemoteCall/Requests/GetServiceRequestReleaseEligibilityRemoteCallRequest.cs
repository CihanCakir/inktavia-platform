namespace Aizen.Modules.Payment.Abstraction.RemoteCall.Requests;

/// <summary>
/// Request sent from Payment module → ServiceRequest module to confirm, by SR id, whether an aged Captured
/// escrow transaction may be released. 1–100 distinct positive ids (enforced by the SR-side validator).
/// </summary>
public sealed class GetServiceRequestReleaseEligibilityRemoteCallRequest
{
    public required IReadOnlyList<long> ServiceRequestIds { get; init; }
}
