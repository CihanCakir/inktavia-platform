using Aizen.Modules.ServiceRequest.Abstraction.Enum;

namespace Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest;

/// <summary>
/// One SR's release-eligibility row. <see cref="Exists"/> is false for an unknown id (<see cref="Status"/> then
/// null). <see cref="IsReleaseEligible"/> is true only when <see cref="Status"/> is in the SR module's own
/// "work done" set (<c>Completed</c> or <c>Closed</c> — both reachable only through an explicit completion/release
/// transition, never by capture age) AND <see cref="HasOpenDispute"/> is false.
/// </summary>
public sealed record ServiceRequestReleaseEligibilityItem(
    long ServiceRequestId, bool Exists, ServiceRequestStatus? Status, bool IsReleaseEligible, bool HasOpenDispute);

/// <summary>Response to <see cref="Request.ServiceRequest.GetServiceRequestReleaseEligibilityRequest"/>.</summary>
public sealed record GetServiceRequestReleaseEligibilityResponse(IReadOnlyList<ServiceRequestReleaseEligibilityItem> Items);
