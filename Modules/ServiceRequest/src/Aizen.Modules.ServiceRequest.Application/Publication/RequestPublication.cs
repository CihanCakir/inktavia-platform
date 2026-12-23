using System.Text.Json;
using Aizen.Modules.ServiceRequest.Abstraction.Enum;
using Aizen.Modules.ServiceRequest.Abstraction.Message;
using Aizen.Modules.ServiceRequest.Application.Realtime;
using Aizen.Modules.ServiceRequest.Domain.Entities.ServiceRequest;
using Aizen.Modules.ServiceRequest.Repository.Mapping;
using Aizen.Modules.ServiceRequest.Repository.Persistence;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Aizen.Modules.ServiceRequest.Application.Publication;

// Scoped like the handler and its unit of work. Only the notification snapshot is durable.
public sealed class RequestPublication(ServiceRequestDbContext db)
{
    internal Func<ServiceRequestRealtimePublisher, CancellationToken, Task>? Realtime { get; set; }
    internal bool Wake { get; set; }
    internal bool InTransaction => db.Database.CurrentTransaction != null || System.Transactions.Transaction.Current != null;

    public void Stage(ServiceRequestEntity entity, long actor, ServiceRequestRealtimeEventType kind, bool announce)
    {
        var dto = entity.ToDto();
        Realtime = (live, ct) => live.PublishAsync(dto.Id, dto.RequestCode, dto.OwnerUserId, null,
            kind, dto, actor, ServiceRequestActorType.Owner, ct);
        if (!announce) return;

        var message = new ServiceRequestPublishedMessage
        {
            ServiceRequestId = dto.Id, RequestCode = dto.RequestCode, OwnerUserId = dto.OwnerUserId,
            Title = dto.Title, ServiceCategoryCode = dto.ServiceCategoryCode, Priority = dto.Priority,
            LocationCityCode = dto.LocationCityCode, LocationCountryCode = dto.LocationCountryCode,
            LocationMarinaName = dto.LocationMarinaName, RequestedStartDate = dto.RequestedStartDate
        };
        db.Set<PublishedRequestOutbox>().Add(new() { Payload = JsonSerializer.Serialize(message) });
        Wake = true;
    }
}

public sealed class PublicationAfterCommit<T, TResult>(
    RequestPublication pending, ServiceRequestRealtimePublisher live, PublicationSignal signal,
    ILogger<PublicationAfterCommit<T, TResult>> logger) : IPipelineBehavior<T,TResult> where T : notnull
{
    public async Task<TResult> Handle(T command, RequestHandlerDelegate<TResult> next, CancellationToken ct)
    {
        try
        {
            var result = await next(ct); // Includes the CQRS save and commit.
            // Even a misordered decorator or ambient transaction must never emit pre-commit.
            // The durable rows will still be picked up by the poller after commit.
            if (pending.InTransaction) return result;
            if (pending.Wake) signal.Set();
            if (pending.Realtime is { } push)
            {
                try { await push(live, ct); }
                catch (Exception ex)
                {
                    // A disconnected client cannot undo a committed write.
                    logger.LogWarning("SR live update unavailable after commit ({Kind})", ex.GetType().Name);
                }
            }
            return result;
        }
        finally { pending.Realtime = null; pending.Wake = false; }
    }
}
