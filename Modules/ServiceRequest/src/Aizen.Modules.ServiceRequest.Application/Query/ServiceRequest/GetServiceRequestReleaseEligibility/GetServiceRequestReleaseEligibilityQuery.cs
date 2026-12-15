using Aizen.Core.CQRS.Message;
using Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest;

namespace Aizen.Modules.ServiceRequest.Application.Query.ServiceRequest.GetServiceRequestReleaseEligibility;

/// <summary>
/// Internal query backing <c>POST /api/v1/servicerequest/internal/payment/release-eligibility</c>. See
/// <see cref="GetServiceRequestReleaseEligibilityResponse"/> for the per-id result shape.
/// </summary>
public sealed class GetServiceRequestReleaseEligibilityQuery : AizenQuery<GetServiceRequestReleaseEligibilityResponse>
{
    public IReadOnlyList<long> ServiceRequestIds { get; }

    public GetServiceRequestReleaseEligibilityQuery(IReadOnlyList<long> serviceRequestIds)
    {
        ServiceRequestIds = serviceRequestIds;
    }
}
