using Aizen.Core.Infrastructure.Api;
using Aizen.Core.RemoteCall.Abstraction;
using Aizen.Modules.Payment.Abstraction.RemoteCall.Requests;
using Aizen.Modules.Payment.Abstraction.RemoteCall.Responses;

namespace Aizen.Modules.Payment.Abstraction.RemoteCall;

/// <summary>
/// payment-api → servicerequest-api: confirms, by SR id, whether an aged Captured escrow transaction may be
/// released before <c>PaymentAutoReleaseEligibilityJob</c> re-publishes <c>ServiceRequestCompletedMessage</c>.
/// Net-new, following the established remote-call pattern (<see cref="IPaymentReferenceDataRemoteCall"/>). This
/// read is token-less: the SR-side endpoint is <c>[AllowAnonymous]</c> (cluster-internal, called by a background
/// job with no user JWT), exactly like the sibling Payment→ReferenceData reads. Read-only.
/// </summary>
public interface IPaymentServiceRequestRemoteCall : IAizenRemoteCall
{
    [AizenRemoteCallPost("/api/v1/servicerequest/internal/payment/release-eligibility")]
    Task<AizenApiResponse<GetServiceRequestReleaseEligibilityRemoteCallResponse>> GetReleaseEligibilityAsync(
        [AizenRemoteCallBody] GetServiceRequestReleaseEligibilityRemoteCallRequest request,
        CancellationToken cancellationToken = default);
}
