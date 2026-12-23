using Aizen.Core.Realtime.Abstraction.Interfaces;
using Aizen.Modules.ServiceRequest.Abstraction.Enum;
using Aizen.Modules.ServiceRequest.Abstraction.Message;
using Aizen.Modules.ServiceRequest.Application.Publication;
using Aizen.Modules.ServiceRequest.Domain.Entities.ServiceRequest;
using Aizen.Modules.ServiceRequest.Repository.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aizen.Modules.ServiceRequest.Application.UnitTests;

public sealed class PublicationTests
{
    private static async Task<ServiceRequestDbContext> Open()
    {
        var db = new ServiceRequestDbContext(new DbContextOptionsBuilder<ServiceRequestDbContext>()
            .UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE published_request_outbox (EventId TEXT PRIMARY KEY, Payload TEXT NOT NULL,
                AvailableUtc TEXT NOT NULL, Lease TEXT, Attempts INTEGER NOT NULL)
            """);
        return db;
    }

    private static void Stage(RequestPublication pending, bool publish = true)
    {
        var entity = ServiceRequestEntity.Create("SR1", 7, 5, "MECH", null, "Work", null,
            ServiceRequestPriority.Normal, null, null, "TR", "34", null, null, null, null, null);
        if (publish) entity.Publish();
        pending.Stage(entity, 7, ServiceRequestRealtimeEventType.ServiceRequestStatusChanged, publish);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnlyCommittedPublicationCanReachEitherTransport(bool commit)
    {
        await using var db = await Open();
        var pending = new RequestPublication(db);
        var live = Substitute.For<IRealtimePublisher>();
        var sender = Substitute.For<IPublicationTransport>();
        var batch = new PublicationBatch(db, sender, NullLogger<PublicationBatch>.Instance);
        var pipeline = new PublicationAfterCommit<int, int>(pending, new(live), new(),
            NullLogger<PublicationAfterCommit<int, int>>.Instance);
        async Task<int> Next(CancellationToken ct)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            Stage(pending);
            await db.SaveChangesAsync(ct);
            Assert.Empty(live.ReceivedCalls());
            await Assert.ThrowsAsync<InvalidOperationException>(() => batch.DrainAsync(ct));
            if (!commit)
            {
                await tx.RollbackAsync(ct);
                throw new IOException("Simulated rollback");
            }
            await tx.CommitAsync(ct);
            return 1;
        }
        if (commit) Assert.Equal(1, await pipeline.Handle(1, Next, default));
        else await Assert.ThrowsAsync<IOException>(() => pipeline.Handle(1, Next, default));
        Assert.Equal(commit ? 2 : 0, live.ReceivedCalls().Count());
        Assert.Equal(commit ? 1 : 0, await batch.DrainAsync(default));
        Assert.Equal(commit ? 1 : 0, sender.ReceivedCalls().Count());
        Assert.Equal(0, await batch.DrainAsync(default));
    }

    [Fact]
    public async Task ReplaysWithSameKeyAfterFailureAndRespectsOtherLeases()
    {
        await using var db = await Open();
        Stage(new(db));
        var rows = db.Set<PublishedRequestOutbox>();
        await db.SaveChangesAsync();
        var id = (await rows.SingleAsync()).EventId;
        var sender = Substitute.For<IPublicationTransport>();
        sender.SendAsync(id, Arg.Any<ServiceRequestPublishedMessage>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new IOException()), Task.CompletedTask);
        var batch = new PublicationBatch(db, sender, NullLogger<PublicationBatch>.Instance);
        Assert.Equal(1, await batch.DrainAsync(default));
        Assert.Equal(1, (await rows.AsNoTracking().SingleAsync()).Attempts);
        Assert.Equal(0, await batch.DrainAsync(default));
        await rows.ExecuteUpdateAsync(s => s.SetProperty(x => x.AvailableUtc, DateTime.UtcNow.AddMinutes(-1)));
        Assert.Equal(1, await batch.DrainAsync(default));
        Assert.Empty(await rows.AsNoTracking().ToListAsync());
        await sender.Received(2).SendAsync(id, Arg.Is<ServiceRequestPublishedMessage>(m => m.RequestCode == "SR1"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NormalDraftDoesNotAnnounceAnOpportunity()
    {
        await using var db = await Open();
        Stage(new(db), false);
        await db.SaveChangesAsync();
        Assert.Empty(await db.Set<PublishedRequestOutbox>().ToListAsync());
    }

    [Fact]
    public async Task AnOuterTransactionSuppressesPrematureSignalRAndMalformedPayloadIsQuarantined()
    {
        await using var db = await Open();
        var pending = new RequestPublication(db);
        var live = Substitute.For<IRealtimePublisher>();
        var pipeline = new PublicationAfterCommit<int,int>(pending, new(live), new(),
            NullLogger<PublicationAfterCommit<int,int>>.Instance);
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await pipeline.Handle(1, async ct =>
            {
                Stage(pending);
                await db.SaveChangesAsync(ct);
                return 1;
            }, default);
            Assert.Empty(live.ReceivedCalls());
            await tx.RollbackAsync();
        }
        db.ChangeTracker.Clear();
        var rows = db.Set<PublishedRequestOutbox>();
        rows.Add(new() { Payload = "{" });
        await db.SaveChangesAsync();
        var batch = new PublicationBatch(db, Substitute.For<IPublicationTransport>(), NullLogger<PublicationBatch>.Instance);
        Assert.Equal(1, await batch.DrainAsync(default));
        Assert.Equal(0, await batch.DrainAsync(default));
        Assert.Equal(9999, (await rows.AsNoTracking().SingleAsync()).AvailableUtc.Year);
    }

    [Fact]
    public async Task BoundedDispatchIsolatesFailedRowsAndDoesNotHoldAnOpenTransaction()
    {
        await using var db = await Open();
        for (var i = 1; i <= 12; i++)
            db.Set<PublishedRequestOutbox>().Add(new() { Payload = "{\"ServiceRequestId\":" + i + "}" });
        await db.SaveChangesAsync();
        var sender = new BarrierTransport();
        var batch = new PublicationBatch(db, sender, NullLogger<PublicationBatch>.Instance);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var drain = batch.DrainAsync(limit.Token);
        try
        {
            await sender.Four.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Null(db.Database.CurrentTransaction);
            Assert.Equal(4, sender.Active);
        }
        finally { sender.Go.TrySetResult(); await drain; }
        Assert.Equal(12, await drain);
        Assert.Equal(12, sender.Calls.Distinct().Count());
        Assert.InRange(sender.Peak, 1, 4);
        var deferred = await db.Set<PublishedRequestOutbox>().AsNoTracking().SingleAsync();
        Assert.Equal(sender.Failed, deferred.EventId);
        Assert.Equal(1, deferred.Attempts);
    }

    [Fact]
    public async Task RepeatedRequestInOneClaimIsSentSeriallyInDueOrder()
    {
        await using var db = await Open();
        var sender = new BarrierTransport();
        var now = DateTime.UtcNow;
        PublishedRequestOutbox Row(int age) => new()
        {
            Payload = "{\"ServiceRequestId\":7}", AvailableUtc = now.AddSeconds(-age)
        };
        var first = Row(10);
        var second = Row(5);
        db.AddRange(second, first);
        await db.SaveChangesAsync();
        sender.Go.SetResult();
        sender.SkipFailure = true;
        var batch = new PublicationBatch(db, sender, NullLogger<PublicationBatch>.Instance);
        Assert.Equal(2, await batch.DrainAsync(default));
        Assert.Equal(new[] { first.EventId, second.EventId }, sender.Calls);
        Assert.Equal(1, sender.Peak);
    }

    [Fact]
    public async Task FifthDistinctPublicationStartsWhileFirstBrokerConfirmationIsOutstanding()
    {
        await using var db = await Open();
        var now = DateTime.UtcNow;
        for (var i = 1; i <= 5; i++)
            db.Set<PublishedRequestOutbox>().Add(new()
            {
                Payload = "{\"ServiceRequestId\":" + i + "}",
                AvailableUtc = now.AddSeconds(i - 10)
            });
        await db.SaveChangesAsync();
        var sender = new DelayedTransport();
        var batch = new PublicationBatch(db, sender, NullLogger<PublicationBatch>.Instance);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var drain = batch.DrainAsync(timeout.Token);
        try
        {
            await sender.Fifth.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.False(drain.IsCompleted);
        }
        finally { sender.Release.TrySetResult(); await drain; }
        Assert.Equal(5, await drain);
        Assert.Empty(await db.Set<PublishedRequestOutbox>().AsNoTracking().ToListAsync());
    }

    private sealed class DelayedTransport : IPublicationTransport
    {
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Fifth = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task SendAsync(Guid id, ServiceRequestPublishedMessage message, CancellationToken ct)
        {
            if (message.ServiceRequestId == 1) await Release.Task.WaitAsync(ct);
            if (message.ServiceRequestId == 5) Fifth.TrySetResult();
        }
    }

    private sealed class BarrierTransport : IPublicationTransport
    {
        public readonly TaskCompletionSource Four = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Go = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly List<Guid> Calls = [];
        public int Active, Peak;
        public Guid Failed;
        public bool SkipFailure;
        public async Task SendAsync(Guid id, ServiceRequestPublishedMessage message, CancellationToken ct)
        {
            lock (Calls)
            {
                Calls.Add(id);
                if (Calls.Count == 1) Failed = id;
                Peak = Math.Max(Peak, ++Active);
                if (Active == 4) Four.TrySetResult();
            }
            try
            {
                await Go.Task.WaitAsync(ct);
                await Task.Yield();
                if (!SkipFailure && id == Failed) throw new IOException();
            }
            finally { lock (Calls) Active--; }
        }
    }
}
