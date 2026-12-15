using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Core.RemoteCall.Abstraction;
using Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall.Requests;
using Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall.Responses;
using Refit;

namespace Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall;

/// <summary>
/// marineintelligence-api → servicerequest-api (marine-intelligence/05, decision 6): the ONLY path by which the
/// agent can ever create a real service request, and only for an already-consumed, hash-verified
/// <c>ApprovalGrantEntity</c> — never reachable by the model. Unlike mi/04's token-less internal reads, this one
/// writes, so it authenticates with a dedicated shared secret (not the trusted-BFF assertion mechanism, which
/// asserts an end-user identity this background job does not have) — <see cref="AizenAuthHeaders.InternalCallerSecret"/>,
/// compared in constant time on the SR side. <see cref="Refit.ApiResponse{T}"/> (not the always-200 envelope) so
/// the caller can distinguish 200/422/404/401/5xx without Refit throwing on anything but a genuinely
/// unreachable host.
/// </summary>
public interface IMarineIntelligenceServiceRequestRemoteCall : IAizenRemoteCall
{
    [AizenRemoteCallPost("/api/v1/servicerequest/internal/marine-intelligence/service-requests")]
    Task<ApiResponse<CreateMarineIntelligenceServiceRequestRemoteCallResponse>> CreateAsync(
        [AizenRemoteCallBody] CreateMarineIntelligenceServiceRequestRemoteCallRequest request,
        [AizenRemoteCallHeader(AizenAuthHeaders.InternalCallerSecret)] string callerSecret,
        CancellationToken cancellationToken = default);
}
