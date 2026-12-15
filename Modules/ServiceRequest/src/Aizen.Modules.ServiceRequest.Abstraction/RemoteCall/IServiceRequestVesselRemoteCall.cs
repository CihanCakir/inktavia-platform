using Aizen.Core.RemoteCall.Abstraction;
using Aizen.Modules.ServiceRequest.Abstraction.RemoteCall.Requests;
using Refit;

namespace Aizen.Modules.ServiceRequest.Abstraction.RemoteCall;

/// <summary>
/// servicerequest-api → vessel-api (marine-intelligence/05, decision 6, investigate step 3): the narrow
/// ownership-only check backing the MarineIntelligence internal create endpoint's vessel-ownership guard.
/// Token-less: the Vessel-side endpoint is <c>[AllowAnonymous]</c> (cluster-internal). Non-generic
/// <see cref="IApiResponse"/> — the response never has a body (204 allowed, 404 not), so there is nothing to
/// deserialize, only a status code to read.
/// </summary>
public interface IServiceRequestVesselRemoteCall : IAizenRemoteCall
{
    [AizenRemoteCallPost("/api/v1/vessels/internal/service-request/ownership-check")]
    Task<IApiResponse> CheckOwnershipAsync(
        [AizenRemoteCallBody] VesselOwnershipCheckRemoteCallRequest request,
        CancellationToken cancellationToken = default);
}
