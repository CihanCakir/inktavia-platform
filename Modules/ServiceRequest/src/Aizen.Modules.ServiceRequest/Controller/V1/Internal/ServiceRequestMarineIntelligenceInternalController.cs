using Aizen.Core.CQRS.Abstraction;
using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Modules.ServiceRequest.Abstraction.Request.ServiceRequest;
using Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest;
using Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest.CreateMarineIntelligenceServiceRequest;
using Aizen.Modules.ServiceRequest.Application.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Aizen.Modules.ServiceRequest.Controller.V1.Internal;

/// <summary>
/// Cluster-internal endpoint called ONLY by the MarineIntelligence module's approved-action path
/// (marine-intelligence/05 decision 6) — the one way an agent-approved proposal ever becomes a real,
/// published service request. Unlike the module's other token-less internal reads, THIS ONE WRITES, so
/// <see cref="AllowAnonymousAttribute">[AllowAnonymous]</see> here does not mean "trust the network boundary
/// alone" — <see cref="InternalCallerSecretValidator"/> gates every request on a dedicated shared secret
/// (<c>AizenAuthHeaders.InternalCallerSecret</c>), compared in constant time, fail-closed: an unconfigured
/// secret on this side rejects every caller with 401, it never falls open. <c>OwnerUserId</c> is taken from the
/// body only on this route — there is no asserted user identity to trust instead.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/v1/servicerequest/internal/marine-intelligence")]
[Tags("Internal - ServiceRequest")]
[DocumentationInfo("Internal ServiceRequest↔MarineIntelligence endpoints", "The only path by which an agent-approved proposal becomes a real, published service request.")]
public sealed class ServiceRequestMarineIntelligenceInternalController : ControllerBase
{
    private readonly IAizenCQRSProcessor _cqrs;
    private readonly IOptions<ServiceRequestInternalCallerOptions> _callerOptions;

    public ServiceRequestMarineIntelligenceInternalController(
        IAizenCQRSProcessor cqrs, IOptions<ServiceRequestInternalCallerOptions> callerOptions)
    {
        _cqrs = cqrs;
        _callerOptions = callerOptions;
    }

    /// <summary>
    /// POST /api/v1/servicerequest/internal/marine-intelligence/service-requests
    /// 2xx → created (or, on idempotent replay, already existed) and published. 401 missing/wrong/unconfigured
    /// caller secret. 404 vessel not owned by the given owner. 422 a definite validation failure (category,
    /// city, priority). 503 the vessel-ownership check itself could not be reached — never 5xx for a business
    /// rule.
    /// </summary>
    [HttpPost("service-requests")]
    [ProducesResponseType(typeof(CreateMarineIntelligenceServiceRequestResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Create(
        [FromBody] CreateMarineIntelligenceServiceRequestRequest request, CancellationToken ct)
    {
        var provided = Request.Headers[AizenAuthHeaders.InternalCallerSecret].ToString();
        if (!InternalCallerSecretValidator.IsValid(provided, _callerOptions.Value.MiCallerSecret))
            return Unauthorized();

        var result = await _cqrs.ProcessAsync<CreateMarineIntelligenceServiceRequestResult>(
            new CreateMarineIntelligenceServiceRequestCommand(
                request.OwnerUserId, request.VesselId, request.ServiceCategoryCode, request.Title,
                request.Description, request.Priority, request.LocationCityCode, request.LocationMarinaName,
                request.IdempotencyKey, request.SourceRunId),
            ct);

        return result!.Outcome switch
        {
            CreateMarineIntelligenceServiceRequestOutcome.Created =>
                Ok(new CreateMarineIntelligenceServiceRequestResponse(result.ServiceRequestId!.Value, result.Status!)),
            CreateMarineIntelligenceServiceRequestOutcome.VesselNotOwned => NotFound(),
            CreateMarineIntelligenceServiceRequestOutcome.ValidationFailed =>
                UnprocessableEntity(new { code = result.ErrorCode }),
            _ => StatusCode(StatusCodes.Status503ServiceUnavailable, new { code = result.ErrorCode }),
        };
    }
}
