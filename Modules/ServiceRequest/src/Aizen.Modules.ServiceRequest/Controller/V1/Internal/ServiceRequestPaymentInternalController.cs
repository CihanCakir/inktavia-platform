using Aizen.Core.CQRS.Abstraction;
using Aizen.Core.Infrastructure.Api;
using Aizen.Modules.ServiceRequest.Abstraction.Request.ServiceRequest;
using Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest;
using Aizen.Modules.ServiceRequest.Application.Query.ServiceRequest.GetServiceRequestReleaseEligibility;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aizen.Modules.ServiceRequest.Controller.V1.Internal;

/// <summary>
/// Cluster-internal (service-to-service) endpoint called by the Payment module's auto-release safety-net job. This
/// is <see cref="AllowAnonymousAttribute">[AllowAnonymous]</see> — token-less — because the caller is a background
/// recurring job with no user JWT to forward, mirroring the existing token-less S2S reads (SR→ReferenceData,
/// Payment→ReferenceData). Security is by network isolation: this route is never published on the public API
/// gateway. Read-only.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/v1/servicerequest/internal/payment")]
[Tags("Internal - ServiceRequest")]
[DocumentationInfo("Internal ServiceRequest↔Payment endpoints", "Cluster-internal read for the Payment auto-release eligibility check.")]
public sealed class ServiceRequestPaymentInternalController : AizenWebApiController
{
    private readonly IAizenCQRSProcessor _cqrs;

    public ServiceRequestPaymentInternalController(IHttpContextAccessor httpContextAccessor, IAizenCQRSProcessor cqrs)
        : base(httpContextAccessor)
    {
        _cqrs = cqrs;
    }

    /// <summary>
    /// POST /api/v1/servicerequest/internal/payment/release-eligibility
    /// For each given SR id, reports whether its escrow may be released (status in the SR "work done" set and no
    /// open dispute). Called once per batch by <c>PaymentAutoReleaseEligibilityJob</c> before it re-publishes
    /// <c>ServiceRequestCompletedMessage</c> for an aged Captured transaction.
    /// </summary>
    [HttpPost("release-eligibility")]
    [ProducesResponseType(typeof(GetServiceRequestReleaseEligibilityResponse), StatusCodes.Status200OK)]
    public async Task<AizenApiResponse<GetServiceRequestReleaseEligibilityResponse?>> GetReleaseEligibility(
        [FromBody] GetServiceRequestReleaseEligibilityRequest request, CancellationToken ct = default)
    {
        var result = await _cqrs.ProcessAsync<GetServiceRequestReleaseEligibilityResponse>(
            new GetServiceRequestReleaseEligibilityQuery(request.ServiceRequestIds), ct);
        return SetResponse(result);
    }
}
