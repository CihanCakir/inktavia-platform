using Aizen.Core.CQRS.Message;
using Aizen.Modules.Vessel.Abstraction.Response.AgentContext;

namespace Aizen.Modules.Vessel.Application.Query.Vessel.GetVesselAgentContext;

/// <summary>
/// Internal query backing <c>POST /api/v1/vessels/internal/marine-intelligence/context</c>. Returns <c>null</c>
/// when the vessel does not exist or <paramref cref="UserId"/> does not hold an active, sufficiently privileged
/// ownership on it — the two cases are indistinguishable by design.
/// </summary>
public sealed class GetVesselAgentContextQuery : AizenQuery<VesselAgentContextResponse>
{
    public long VesselId { get; }
    public long UserId { get; }

    public GetVesselAgentContextQuery(long vesselId, long userId)
    {
        VesselId = vesselId;
        UserId = userId;
    }
}
