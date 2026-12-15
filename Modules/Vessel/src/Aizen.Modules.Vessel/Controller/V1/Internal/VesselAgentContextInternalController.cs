using Aizen.Core.CQRS.Abstraction;
using Aizen.Modules.Vessel.Abstraction.Request.AgentContext;
using Aizen.Modules.Vessel.Abstraction.Response.AgentContext;
using Aizen.Modules.Vessel.Application.Query.Vessel.GetVesselAgentContext;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aizen.Modules.Vessel.Controller.V1.Internal;

/// <summary>
/// Cluster-internal (service-to-service) endpoint called by the MarineIntelligence module's
/// <c>get_vessel_context</c> agent tool. <see cref="AllowAnonymousAttribute">[AllowAnonymous]</see> — token-less —
/// because the caller is a module-to-module call with no user JWT to forward, mirroring the existing token-less
/// S2S reads. Security is by network isolation: this route is never published on the public API gateway.
/// Returns a literal 404 (not the usual always-200 envelope) when the vessel does not exist or is not owned by
/// the given user the way the agent requires — the gateway tool maps that straight to its own "not-found" result.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/v1/vessels/internal/marine-intelligence")]
[Tags("Internal - Vessel")]
[DocumentationInfo("Internal Vessel↔MarineIntelligence endpoints", "Cluster-internal, ownership-checked, minimized vessel read for the agent's get_vessel_context tool.")]
public sealed class VesselAgentContextInternalController : ControllerBase
{
    private readonly IAizenCQRSProcessor _cqrs;

    public VesselAgentContextInternalController(IAizenCQRSProcessor cqrs)
    {
        _cqrs = cqrs;
    }

    /// <summary>POST /api/v1/vessels/internal/marine-intelligence/context</summary>
    [HttpPost("context")]
    [ProducesResponseType(typeof(VesselAgentContextResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetContext([FromBody] VesselAgentContextRequest request, CancellationToken ct = default)
    {
        var result = await _cqrs.ProcessAsync<VesselAgentContextResponse>(
            new GetVesselAgentContextQuery(request.VesselId, request.UserId), ct);
        return result is null ? NotFound() : Ok(result);
    }
}
