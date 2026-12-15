using Aizen.Modules.ServiceRequest.Abstraction.Enum;

namespace Aizen.Modules.ServiceRequest.Domain.ReadModel;

[DocumentationInfo("Service request release-eligibility row",
    "One (id → status, open-dispute) projection row for the Payment auto-release eligibility check. Read-only.")]
public sealed class ServiceRequestReleaseEligibilityRow
{
    public long Id { get; set; }
    public ServiceRequestStatus Status { get; set; }
    public bool HasOpenDispute { get; set; }
}
