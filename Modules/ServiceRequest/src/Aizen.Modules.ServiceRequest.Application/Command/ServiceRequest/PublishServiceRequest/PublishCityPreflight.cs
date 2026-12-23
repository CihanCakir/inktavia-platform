using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore.Metadata;
using Aizen.Modules.ServiceRequest.Abstraction.RemoteCall;
using Aizen.Modules.ServiceRequest.Abstraction.Response.ServiceRequest;
using Aizen.Modules.ServiceRequest.Repository.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest;

public sealed class PublishCityPreflight(ServiceRequestDbContext db, IServiceRequestReferenceDataRemoteCall referenceData)
    : IPipelineBehavior<PublishServiceRequestCommand, UpdateServiceRequestResponse>
{
    // Compile per model, not per request. Cache neither locations nor tracked entities.
    private sealed record Location(string? LocationCountryCode, string? LocationCityCode);
    private static readonly ConditionalWeakTable<IModel, Func<ServiceRequestDbContext, long, CancellationToken, Task<Location?>>> Lookups = new();

    public async Task<UpdateServiceRequestResponse> Handle(PublishServiceRequestCommand command,
        RequestHandlerDelegate<UpdateServiceRequestResponse> next, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Project only the lookup keys. The handler must still read fresh tracked state inside its transaction.
        var lookup = Lookups.GetValue(db.Model, static _ => EF.CompileAsyncQuery(
            (ServiceRequestDbContext context, long id, CancellationToken ct) =>
                context.ServiceRequests.AsNoTracking().Where(row => row.Id == id && !row.IsDeleted)
                    .Select(row => new Location(row.LocationCountryCode, row.LocationCityCode))
                    .FirstOrDefault()));
        var location = await lookup(db, command.ServiceRequestId, cancellationToken);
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
