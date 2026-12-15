using Aizen.Core.CQRS.Handler;
using Aizen.Modules.Vessel.Abstraction.Response.AgentContext;
using Aizen.Modules.Vessel.Repository.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.Vessel.Application.Query.Vessel.GetVesselAgentContext;

/// <summary>
/// One query: vessel by id, owned (<see cref="VesselOwnershipPredicate"/>) by the given user. A non-existent
/// vessel and a vessel that exists but is not owned this way both return <c>null</c> — the caller (the
/// MarineIntelligence tool gateway) must not be able to tell the two apart.
/// </summary>
[DocumentationInfo("Get Vessel Agent Context Query Handler", "Ownership-checked, minimized vessel read for the MarineIntelligence agent's get_vessel_context tool.")]
public sealed class GetVesselAgentContextQueryHandler
    : AizenQueryHandler<GetVesselAgentContextQuery, VesselAgentContextResponse>
{
    private readonly VesselDbContext _db;

    public GetVesselAgentContextQueryHandler(VesselDbContext db)
    {
        _db = db;
    }

    public override async Task<VesselAgentContextResponse?> Handle(
        GetVesselAgentContextQuery request, CancellationToken cancellationToken)
    {
        var vessel = await _db.Vessels
            .Include(v => v.Specification)
            .Include(v => v.Engines)
            .Where(v => v.Id == request.VesselId && v.Owners.Any(o =>
                o.UserId == request.UserId &&
                o.OwnershipStatus == VesselOwnershipPredicate.RequiredStatus &&
                VesselOwnershipPredicate.AllowedRoles.Contains(o.Role)))
            .FirstOrDefaultAsync(cancellationToken);

        if (vessel is null) return null;

        var specification = vessel.Specification;
        return new VesselAgentContextResponse(
            vessel.Id,
            vessel.VesselTypeCode,
            vessel.VesselUsageTypeCode,
            specification?.Brand,
            specification?.Model,
            specification?.ProductionYear,
            specification?.LengthValue,
            specification?.LengthUnitCode,
            specification?.HullMaterialCode,
            vessel.HomeCityCode,
            vessel.HomeMarinaName,
            vessel.Engines.Select(e => new VesselAgentEngineDto(
                e.EngineTypeCode,
                e.FuelTypeCode,
                e.Brand,
                e.Model,
                e.HorsePower,
                e.ProductionYear,
                e.IsPrimary,
                e.PropulsionType)).ToList());
    }
}
