using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Services;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.Vessel;
using Aizen.Core.CQRS.Handler;
using Aizen.Core.Infrastructure.Exception;
using Aizen.Modules.Vessel.Abstraction.Request.Location;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.Vessel;

/// <summary>
/// Sets the owner's EXPLICIT location choice. Resolve → ownership gate → (when a MarinaId is given) resolve the
/// marina's name + coordinates from ReferenceData and denormalize them into the Vessel-module write, so the Vessel
/// module never has to call ReferenceData. An all-null body clears the selection. Returns the stored selection.
/// </summary>
public sealed class SetMobileVesselSelectedLocationCommandHandler
    : AizenCommandHandler<SetMobileVesselSelectedLocationCommand, MobileSelectedLocationDto>
{
    private readonly IParticipantProfileResolver _resolver;
    private readonly IVesselRemoteCall _vessel;
    private readonly IReferenceDataRemoteCall _referenceData;

    public SetMobileVesselSelectedLocationCommandHandler(
        IParticipantProfileResolver resolver, IVesselRemoteCall vessel, IReferenceDataRemoteCall referenceData)
    {
        _resolver = resolver;
        _vessel = vessel;
        _referenceData = referenceData;
    }

    public override async Task<MobileSelectedLocationDto?> Handle(
        SetMobileVesselSelectedLocationCommand request, CancellationToken cancellationToken)
    {
        var payload = request.Request ?? throw new AizenBusinessException("Selected-location payload is required.");
        if (payload.Lat is < -90 or > 90)
            throw new AizenBusinessException("'lat' must be between -90 and 90.");
        if (payload.Lng is < -180 or > 180)
            throw new AizenBusinessException("'lng' must be between -180 and 180.");

        var resolvedProfileId = await _resolver.ResolveIdAsync(cancellationToken);
        if (resolvedProfileId is not > 0)
            throw new AizenBusinessException("No participant profile is linked to this account yet.");

        var ownership = await _vessel.GetCurrentOwnership(request.VesselId);
        if (ownership is not { Header.IsSuccess: true, Body.IsActiveOwner: true })
            throw new AizenBusinessException("Vessel not found.");

        var moduleRequest = new SetVesselSelectedLocationRequest
        {
            CustomLabel = payload.CustomLabel,
            Latitude = (decimal?)payload.Lat,
            Longitude = (decimal?)payload.Lng,
        };

        // Marina pick → resolve name + coords once, here, and denormalize into the write. Coordinates the client
        // supplied win; otherwise fall back to the marina's own position.
        if (payload.MarinaId is > 0)
        {
            var lookup = await _referenceData.GetMarinaById(payload.MarinaId.Value);
            if (lookup is not { Header.IsSuccess: true, Body: { } marina } || marina.Id != payload.MarinaId)
                throw new AizenBusinessException("Marina not found.");

            moduleRequest.MarinaId = marina.Id;
            moduleRequest.MarinaName = marina.Name;
            moduleRequest.Latitude ??= marina.Latitude;
            moduleRequest.Longitude ??= marina.Longitude;
        }

        var resp = await _vessel.SetVesselSelectedLocation(request.VesselId, moduleRequest);
        if (resp is not { Header.IsSuccess: true, Body: not null })
            throw new AizenBusinessException("Vessel location could not be updated.");
        var sel = resp.Body.SelectedLocation;
        if (moduleRequest.MarinaId.HasValue && sel?.MarinaId != moduleRequest.MarinaId)
            throw new AizenBusinessException("Vessel location could not be verified.");
        if (sel is null)
            return null; // cleared

        return new MobileSelectedLocationDto
        {
            MarinaId = sel.MarinaId,
            MarinaName = sel.MarinaName,
            CustomLabel = sel.CustomLabel,
            Latitude = (double?)sel.Latitude,
            Longitude = (double?)sel.Longitude,
            SetAt = sel.SetAt,
        };
    }
}
