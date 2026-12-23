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
}
