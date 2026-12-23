using Aizen.Modules.ServiceRequest.Abstraction.RemoteCall;
using Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest;
using Aizen.Modules.ServiceRequest.Repository.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest;

public sealed class PublishCityPreflight(ServiceRequestDbContext db, IServiceRequestReferenceDataRemoteCall referenceData)
    : IPipelineBehavior<PublishServiceRequestCommand, UpdateServiceRequestResponse>
{
    public async Task<UpdateServiceRequestResponse> Handle(PublishServiceRequestCommand command,
        RequestHandlerDelegate<UpdateServiceRequestResponse> next, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Project only the lookup keys. The handler must still read fresh tracked state inside its transaction.
        var location = await db.ServiceRequests.AsNoTracking()
            .Where(row => row.Id == command.ServiceRequestId && !row.IsDeleted)
            .Select(row => new { row.LocationCountryCode, row.LocationCityCode })
            .FirstOrDefaultAsync(cancellationToken);
        if (location == null || string.IsNullOrWhiteSpace(location.LocationCityCode))
            return await next(cancellationToken);

        var country = location.LocationCountryCode ?? "TR";
        await CreateCityPreflight.ValidateAsync(referenceData, country, location.LocationCityCode);
        cancellationToken.ThrowIfCancellationRequested();
        command.ValidatedLocation = (country, location.LocationCityCode);
        try
        {
            return await next(cancellationToken);
        }
        finally
        {
            command.ValidatedLocation = null;
        }
    }
}
