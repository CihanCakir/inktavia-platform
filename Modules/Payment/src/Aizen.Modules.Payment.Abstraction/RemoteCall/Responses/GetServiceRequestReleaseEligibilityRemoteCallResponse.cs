using Aizen.Modules.ServiceRequest.Abstraction.Enum;
using System.Text.Json.Serialization;

namespace Aizen.Modules.Payment.Abstraction.RemoteCall.Responses;

/// <summary>
/// Use the producer's enum so Refit can read both names and legacy numeric values.
/// An absent status is valid for an unknown request. Missing dispute data must fail closed.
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
    public ServiceRequestStatus? Status { get; init; }
    public bool IsReleaseEligible { get; init; }
    [JsonRequired]
    public bool HasOpenDispute { get; init; }
}
