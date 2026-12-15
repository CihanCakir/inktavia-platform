namespace Aizen.Modules.ServiceRequest.Abstraction.Request.ServiceRequest;

/// <summary>
/// Internal (cluster-only) request: for each given SR id, reports whether its escrow may be released. Called by
/// Payment's auto-release safety-net job before it re-publishes <c>ServiceRequestCompletedMessage</c> for an aged
/// Captured transaction, so the release is confirmed by SR state rather than by capture age alone. 1–100 distinct
/// positive ids.
/// </summary>
public sealed record GetServiceRequestReleaseEligibilityRequest(IReadOnlyList<long> ServiceRequestIds);
