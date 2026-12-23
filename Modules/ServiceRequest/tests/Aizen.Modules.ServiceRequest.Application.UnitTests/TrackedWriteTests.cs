using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Core.Messagebus.Abstraction.Senders;
using Aizen.Core.Realtime.Abstraction.Interfaces;
using Aizen.Modules.ServiceRequest.Abstraction.Enum;
using Aizen.Modules.ServiceRequest.Abstraction.RemoteCall;
using Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest;
using Aizen.Modules.ServiceRequest.Domain.Entities.ServiceRequest;
using Aizen.Modules.ServiceRequest.Repository.Persistence;
using Aizen.Modules.ServiceRequest.Repository.Repositories;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Aizen.Modules.ServiceRequest.Application.UnitTests;

public sealed class TrackedWriteTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StatusChangeKeepsUnrelatedColumnsCleanAndPersistsHistory(bool publish)
    {
        var options = new DbContextOptionsBuilder<ServiceRequestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ServiceRequestDbContext(options);
        var entity = ServiceRequestEntity.Create("TEST", 7, 5, "MECH", null, "Service", null,
            ServiceRequestPriority.Normal, null, null, null, null, null, null, null, null, null);
        if (!publish) entity.Publish();
        db.ServiceRequests.Add(entity);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var info = Substitute.For<IAizenInfoAccessor>();
        var users = Substitute.For<IAizenUserInfoAccessor>();
        users.UserInfo.Returns(new AizenUserInfo { UserId = 7 });
        info.UserInfoAccessor.Returns(users);
        var repo = new ServiceRequestRepository(db);
        var live = Substitute.For<IRealtimePublisher>();
        var bus = Substitute.For<IAizenMessagePublisher>();
        if (publish)
            await new PublishServiceRequestCommandHandler(repo, info, new(db),
                Substitute.For<IServiceRequestReferenceDataRemoteCall>()).Handle(new(entity.Id), default);
        else
            await new CancelServiceRequestCommandHandler(repo, info, new(live), bus, new(db))
                .Handle(new(entity.Id, new() { Reason = "test" }) { RequireOwner = true }, default);

        var entry = Assert.Single(db.ChangeTracker.Entries<ServiceRequestEntity>());
        var changed = entry.Properties.Where(p => p.IsModified).Select(p => p.Metadata.Name).ToArray();
        Assert.Contains(nameof(entity.Status), changed);
        Assert.DoesNotContain(nameof(entity.Title), changed);
        Assert.DoesNotContain(nameof(entity.OwnerUserId), changed);
        Assert.Contains(publish ? nameof(entity.PublishedAt) : nameof(entity.CancelledAt), changed);
        if (publish) Assert.Single(db.Set<PublishedRequestOutbox>().Local);
        else Assert.Single(bus.ReceivedCalls());
        // A separate writer changes only the title after the handler has read the aggregate.
        await using (var writer = new ServiceRequestDbContext(options))
        {
            var other = await writer.ServiceRequests.SingleAsync();
            writer.Entry(other).Property(r => r.Title).CurrentValue = "Updated elsewhere";
            await writer.SaveChangesAsync();
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var saved = await db.ServiceRequests.Include(s => s.StatusHistory).SingleAsync();
        Assert.Equal(publish ? ServiceRequestStatus.Open : ServiceRequestStatus.Cancelled, saved.Status);
        Assert.Single(saved.StatusHistory);
        Assert.Equal("Updated elsewhere", saved.Title);
    }
}
