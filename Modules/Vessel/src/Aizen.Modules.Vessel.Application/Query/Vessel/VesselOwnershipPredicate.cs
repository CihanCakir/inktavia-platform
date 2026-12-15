using Aizen.Modules.Vessel.Abstraction.Enum;

namespace Aizen.Modules.Vessel.Application.Query.Vessel;

/// <summary>
/// The one ownership rule every internal "does this vessel belong to this user" read uses (marine-intelligence/03
/// decision 2): Active status, and a role allowed to act for the vessel. <see cref="AllowedRoles"/> is shared so
/// the MarineIntelligence agent-context read and the ServiceRequest ownership-check read can never silently
/// drift apart — each still writes its own inline <c>Owners.Any(...)</c> lambda (required for EF's SQL
/// translation; an <c>Expression&lt;Func&lt;...&gt;&gt;</c> value cannot be passed into a navigation
/// collection's <c>Any</c>), but both reference this one array for "which roles count as an owner".
/// </summary>
public static class VesselOwnershipPredicate
{
    public static readonly VesselOwnershipRole[] AllowedRoles =
    {
        VesselOwnershipRole.PrimaryOwner,
        VesselOwnershipRole.CoOwner,
        VesselOwnershipRole.Manager,
        VesselOwnershipRole.Captain
    };

    public const VesselOwnershipStatus RequiredStatus = VesselOwnershipStatus.Active;
}
