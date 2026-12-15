using Aizen.Core.CQRS.Message;

namespace Aizen.Modules.Vessel.Application.Query.Vessel.GetVesselOwnership;

/// <summary>marine-intelligence/05 decision 6 (investigate step 3) — a narrow ownership-only read, used by the
/// ServiceRequest module's internal create endpoint. Shares <see cref="VesselOwnershipPredicate"/> with the
/// MarineIntelligence agent-context read, so the two can never silently drift apart.</summary>
public sealed class GetVesselOwnershipQuery : AizenQuery<bool>
{
    public long VesselId { get; }
    public long UserId { get; }

    public GetVesselOwnershipQuery(long vesselId, long userId)
    {
        VesselId = vesselId;
        UserId = userId;
    }
}
