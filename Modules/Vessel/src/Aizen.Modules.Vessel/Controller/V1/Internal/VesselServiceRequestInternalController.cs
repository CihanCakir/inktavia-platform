using Aizen.Core.CQRS.Abstraction;
using Aizen.Modules.Vessel.Abstraction.Request.ServiceRequest;
using Aizen.Modules.Vessel.Application.Query.Vessel.GetVesselOwnership;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aizen.Modules.Vessel.Controller.V1.Internal;

/// <summary>
/// Cluster-internal (service-to-service) endpoint called by the ServiceRequest module's internal SR-create
/// endpoint (marine-intelligence/05 decision 6, investigate step 3). <see cref="AllowAnonymousAttribute">[AllowAnonymous]</see>
/// — token-less — because the caller is a module-to-module read with no user JWT to forward, mirroring the
/// existing token-less S2S reads. Security is by network isolation: this route is never published on the public
/// API gateway. Deliberately narrow — no vessel data in the response, unlike the MarineIntelligence agent-context
/// read, which this is NOT: a different caller gets its own endpoint rather than reusing one named for another
/// module's purpose (the repo's own convention — see Payment/CargoDry/ServiceRequest's per-caller internal
/// controllers).
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/v1/vessels/internal/service-request")]
[Tags("Internal - Vessel")]
[DocumentationInfo("Internal Vessel↔ServiceRequest endpoints", "Cluster-internal, narrow ownership-only read for the SR internal create endpoint's vessel-ownership check.")]
public sealed class VesselServiceRequestInternalController : ControllerBase
{
    private readonly IAizenCQRSProcessor _cqrs;

    public VesselServiceRequestInternalController(IAizenCQRSProcessor cqrs)
    {
        _cqrs = cqrs;
    }

    /// <summary>POST /api/v1/vessels/internal/service-request/ownership-check — 204 when the vessel belongs to
    /// the given user with an allowed role; 404 otherwise (not-owned and not-existing are identical).</summary>
    [HttpPost("ownership-check")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CheckOwnership([FromBody] VesselOwnershipCheckRequest request, CancellationToken ct = default)
    {
        var owned = await _cqrs.ProcessAsync<bool>(new GetVesselOwnershipQuery(request.VesselId, request.UserId), ct);
        return owned ? NoContent() : NotFound();
    }
}
