using Aizen.Core.CQRS.Handler;
using Aizen.Modules.Vessel.Repository.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.Vessel.Application.Query.Vessel.GetVesselOwnership;

public sealed class GetVesselOwnershipQueryHandler : AizenQueryHandler<GetVesselOwnershipQuery, bool>
{
    private readonly VesselDbContext _db;

    public GetVesselOwnershipQueryHandler(VesselDbContext db)
    {
        _db = db;
    }

    public override Task<bool> Handle(GetVesselOwnershipQuery request, CancellationToken cancellationToken)
    {
        return _db.Vessels
            .Where(v => v.Id == request.VesselId && v.Owners.Any(o =>
                o.UserId == request.UserId &&
                o.OwnershipStatus == VesselOwnershipPredicate.RequiredStatus &&
                VesselOwnershipPredicate.AllowedRoles.Contains(o.Role)))
            .AnyAsync(cancellationToken);
    }
}
