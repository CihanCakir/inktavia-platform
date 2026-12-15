using Aizen.Core.RemoteCall.Abstraction;
using Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall.Requests;
using Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall.Responses;
using Refit;

namespace Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall;

/// <summary>
/// marineintelligence-api → vessel-api: the ownership-checked, minimized vessel read backing the
/// <c>get_vessel_context</c> agent tool (marine-intelligence/03). Token-less: the Vessel-side endpoint is
/// <c>[AllowAnonymous]</c> (cluster-internal). Returns <see cref="ApiResponse{T}"/> rather than the codebase's
/// usual always-200 <c>AizenApiResponse&lt;T&gt;</c> envelope because the caller must distinguish a literal 404
/// (not found / not owned) from a successful read without Refit throwing <see cref="ApiException"/> on the 404.
/// </summary>
public interface IMarineIntelligenceVesselRemoteCall : IAizenRemoteCall
{
    [AizenRemoteCallPost("/api/v1/vessels/internal/marine-intelligence/context")]
    Task<ApiResponse<VesselAgentContextRemoteCallResponse>> GetVesselAgentContextAsync(
        [AizenRemoteCallBody] VesselAgentContextRemoteCallRequest request,
        CancellationToken cancellationToken = default);
}
