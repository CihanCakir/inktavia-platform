using System.Text.Json;
using System.Threading.Channels;
using Aizen.Core.Messagebus.Abstraction.Messages;
using Aizen.Modules.ServiceRequest.Abstraction.Message;
using Aizen.Modules.ServiceRequest.Repository.Persistence;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aizen.Modules.ServiceRequest.Application.Publication;

public sealed class PublicationSignal
{
    private readonly Channel<bool> _channel = Channel.CreateBounded<bool>(1);
    public void Set() => _channel.Writer.TryWrite(true);
    public async Task WaitAsync(CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(2)); // Also recover work committed before a process exit.
        try { await _channel.Reader.ReadAsync(deadline.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
    }
}

public interface IPublicationTransport
{
    Task SendAsync(Guid id, ServiceRequestPublishedMessage message, CancellationToken ct);
}

public sealed class PublicationTransport(IPublishEndpoint endpoint) : IPublicationTransport
{
    public Task SendAsync(Guid id, ServiceRequestPublishedMessage message, CancellationToken ct)
        => endpoint.Publish(new AizenPrepareMessage<ServiceRequestPublishedMessage>
            { Id = id.ToString(), Message = message }, context => context.MessageId = id, ct);
}

// The claim is an atomic compare-and-set. No database connection stays checked out during broker I/O.
// Delivery is at least once. A replay carries the same envelope and transport ID.
public sealed class PublicationBatch(ServiceRequestDbContext db, IPublicationTransport transport,
    ILogger<PublicationBatch> logger)
{
    public async Task<int> DrainAsync(CancellationToken ct)
    {
        if (db.Database.CurrentTransaction != null) throw new InvalidOperationException("Use an independent scope");
        var rows = db.Set<PublishedRequestOutbox>();
        var now = DateTime.UtcNow;
        var ids = await rows.AsNoTracking().Where(x => x.AvailableUtc <= now)
            .OrderBy(x => x.AvailableUtc).ThenBy(x => x.EventId)
            .Select(x => x.EventId).Take(12).ToArrayAsync(ct);
        if (ids.Length == 0) return 0;
        var token = Guid.NewGuid();
        var expires = DateTime.UtcNow.AddMinutes(2);
        var count = await rows.Where(x => ids.Contains(x.EventId) && x.AvailableUtc <= now)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.Lease, token)
                .SetProperty(x => x.AvailableUtc, expires).SetProperty(x => x.Attempts, x => x.Attempts + 1), ct);
        if (count == 0) return 0;
        var owned = rows.Where(x => ids.Contains(x.EventId) && x.Lease == token);
        var sent = new List<Guid>();
        foreach (var row in await owned.AsNoTracking().ToListAsync(ct))
        {
            ct.ThrowIfCancellationRequested();
            if (DateTime.UtcNow >= expires.AddSeconds(-10)) break;
            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(TimeSpan.FromSeconds(5));
                var payload = JsonSerializer.Deserialize<ServiceRequestPublishedMessage>(row.Payload)
                    ?? throw new JsonException();
                await transport.SendAsync(row.EventId, payload, deadline.Token);
                sent.Add(row.EventId);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError("SR outbox delivery deferred ({Kind}), attempt {Attempt}", ex.GetType().Name, row.Attempts);
                var quarantine = row.Attempts >= 8 || ex is JsonException;
                if (quarantine)
                    logger.LogCritical("SR publication quarantined after {Attempt} attempts. Inspect the outbox.", row.Attempts);
                var retry = quarantine ? DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc)
                    : DateTime.UtcNow.AddSeconds(1 << row.Attempts);
                await owned.Where(x => x.EventId == row.EventId)
                    .ExecuteUpdateAsync(set => set.SetProperty(x => x.AvailableUtc, retry), ct);
            }
        }
        if (sent.Count > 0)
            await owned.Where(x => sent.Contains(x.EventId)).ExecuteDeleteAsync(ct);
        return count;
    }
}

public sealed class PublicationWorker(IServiceScopeFactory scopes, PublicationSignal signal,
    ILogger<PublicationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                if (await scope.ServiceProvider.GetRequiredService<PublicationBatch>().DrainAsync(stoppingToken) > 0)
                    continue;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                logger.LogError("SR outbox poll failed ({Kind})", ex.GetType().Name);
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
            await signal.WaitAsync(stoppingToken);
        }
    }
}
