namespace Aizen.Modules.Payment.Abstraction.RemoteCall.Responses;

/// <summary>
/// Response from ServiceRequest module's release-eligibility read. Local duplicate of the SR-side response shape
/// (<c>GetServiceRequestReleaseEligibilityResponse</c>) on purpose — Payment does not reference
/// ServiceRequest.Abstraction. <see cref="ServiceRequestReleaseEligibilityRemoteCallItem.Status"/> binds to the
/// same wire field as the SR-side <c>ServiceRequestStatus?</c> property, but as the raw int code — the SR host has
/// no string-enum JSON converter, so the SR enum is serialized as its underlying int, not its name.
/// </summary>
public sealed class GetServiceRequestReleaseEligibilityRemoteCallResponse
{
    public required IReadOnlyList<ServiceRequestReleaseEligibilityRemoteCallItem> Items { get; init; }
}

/// <summary>One SR's release-eligibility row, as seen from Payment. See the response-level remarks.</summary>
public sealed class ServiceRequestReleaseEligibilityRemoteCallItem
{
    public required long ServiceRequestId { get; init; }
    public bool Exists { get; init; }
    public int? Status { get; init; }
    public bool IsReleaseEligible { get; init; }
    public bool HasOpenDispute { get; init; }
}
