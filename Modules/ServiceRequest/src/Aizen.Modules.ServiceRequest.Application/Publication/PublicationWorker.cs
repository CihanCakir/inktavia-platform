using System.Diagnostics;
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

public sealed class PublicationTransport(IBus endpoint) : IPublicationTransport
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
        var due = await rows.AsNoTracking().Where(x => x.AvailableUtc <= now)
            .OrderBy(x => x.AvailableUtc).ThenBy(x => x.EventId)
            .Select(x => new { x.EventId, x.AvailableUtc, x.Attempts }).Take(12).ToArrayAsync(ct);
        if (due.Length == 0) return 0;
        var ids = due.Select(x => x.EventId).ToArray();
        var token = Guid.NewGuid();
        var expires = DateTime.UtcNow.AddMinutes(2);
        var count = await rows.Where(x => ids.Contains(x.EventId) && x.AvailableUtc <= now)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.Lease, token)
                .SetProperty(x => x.AvailableUtc, expires).SetProperty(x => x.Attempts, x => x.Attempts + 1), ct);
        if (count == 0) return 0;
        var owned = rows.Where(x => ids.Contains(x.EventId) && x.Lease == token);
        var sent = new List<Guid>();
        var claimed = DateTime.UtcNow;
        var batch = (await owned.AsNoTracking().ToListAsync(ct))
            .OrderBy(x => Array.IndexOf(ids, x.EventId)).ToArray();
        var decoded = batch.ToDictionary(x => x.EventId, Decode);
        // Keep the original due order inside a claim when the same request occurs twice.
        // Independent claims and future retries still have at-least-once semantics.
        var distinctRequests = decoded.Values.Select(m => m?.ServiceRequestId).Distinct().Count();
        var width = distinctRequests == batch.Length && decoded.Values.All(m => m?.ServiceRequestId > 0) ? 4 : 1;
        // Refill a free slot immediately instead of waiting for the slowest acknowledgement
        // in each group of four. A single worker preserves due order for repeated requests.
        // Only the transport is shared. Join every worker before any further EF operation.
        var next = -1;
        var outcomes = new (PublishedRequestOutbox Row, Exception? Error)?[batch.Length];
        async Task Deliver()
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var index = Interlocked.Increment(ref next);
                if (index >= batch.Length || DateTime.UtcNow >= expires.AddSeconds(-10)) return;
                outcomes[index] = await Publish(batch[index]);
            }
        }
        await Task.WhenAll(Enumerable.Range(0, width).Select(_ => Deliver()));
        foreach (var outcome in outcomes)
        {
            if (outcome is not { } result) continue; // lease deadline reached, retry later
            var (row, error) = result;
            if (error == null)
            {
                sent.Add(row.EventId);
                continue;
            }
            logger.LogError("SR outbox delivery deferred ({Kind}), attempt {Attempt}", error.GetType().Name, row.Attempts);
            var quarantine = row.Attempts >= 8 || error is JsonException;
            if (quarantine)
                logger.LogCritical("SR publication quarantined after {Attempt} attempts. Inspect the outbox.", row.Attempts);
            var retry = quarantine ? DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc)
                : DateTime.UtcNow.AddSeconds(1 << row.Attempts);
            await owned.Where(x => x.EventId == row.EventId)
                .ExecuteUpdateAsync(set => set.SetProperty(x => x.AvailableUtc, retry), ct);
        }

        static ServiceRequestPublishedMessage? Decode(PublishedRequestOutbox row)
        {
            try { return JsonSerializer.Deserialize<ServiceRequestPublishedMessage>(row.Payload); }
            catch (JsonException) { return null; }
        }

        async Task<(PublishedRequestOutbox Row, Exception? Error)> Publish(PublishedRequestOutbox row)
        {
            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(TimeSpan.FromSeconds(5));
                var payload = decoded[row.EventId]
                    ?? throw new JsonException();
                var started = DateTime.UtcNow;
                var timer = Stopwatch.GetTimestamp();
                await transport.SendAsync(row.EventId, payload, deadline.Token);
                var elapsed = Stopwatch.GetElapsedTime(timer).TotalMilliseconds;
                var candidate = due.Single(x => x.EventId == row.EventId);
                // First availability includes transaction commit. Retries start at the next eligible instant.
                double? wait = candidate.Attempts + 1 == row.Attempts && claimed >= candidate.AvailableUtc
                    ? (claimed - candidate.AvailableUtc).TotalMilliseconds : null;
                logger.LogInformation(
                    "SR outbox {ServiceRequestId} attempt={Attempt} stageToClaimMs={StageToClaimMs} retryReadyToClaimMs={RetryReadyToClaimMs} claimToSendMs={ClaimToSendMs} publishAwaitMs={PublishAwaitMs}",
                    payload.ServiceRequestId, row.Attempts, row.Attempts == 1 ? wait : null, row.Attempts > 1 ? wait : null,
                    started >= claimed ? (started - claimed).TotalMilliseconds : (double?)null, elapsed);
                return (row, null);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { return (row, ex); }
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
