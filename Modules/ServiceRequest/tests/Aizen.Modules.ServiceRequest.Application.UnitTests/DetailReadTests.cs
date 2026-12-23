using Aizen.Modules.ServiceRequest.Abstraction.Enum;
using Aizen.Modules.ServiceRequest.Application.Query.ServiceRequest;
using Aizen.Modules.ServiceRequest.Domain.Entities.ServiceRequest;
using Aizen.Modules.ServiceRequest.Repository.Persistence;
using Aizen.Modules.ServiceRequest.Repository.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.ServiceRequest.Application.UnitTests;

public sealed class DetailReadTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DetailReturnsBothCollectionsWithoutTrackingAndWritesStillTrack(bool relational)
    {
        var options = new DbContextOptionsBuilder<ServiceRequestDbContext>();
        if (relational) options.UseSqlite("Data Source=:memory:");
        else options.UseInMemoryDatabase(Guid.NewGuid().ToString());
        await using var db = new ServiceRequestDbContext(options.Options);
        if (relational) await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        var row = ServiceRequestEntity.Create("SR1", 7, 5, "MECH", null, "Work", null,
            ServiceRequestPriority.Normal, null, null, "TR", "34", null, null, null, null, null);
        db.ServiceRequests.Add(row);
        for (var i = 0; i < 2; i++)
        {
            row.AddItem(ServiceRequestItemEntity.Create(row.Id, ServiceRequestItemType.Service,
                $"Task {i}", null, 1, null, null, i));
            row.AddStatusHistory(ServiceRequestStatusHistoryEntity.Create(row.Id,
                ServiceRequestStatus.Draft, ServiceRequestStatus.Draft, $"Step {i}", 7, ServiceRequestActorType.Owner));
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var repo = new ServiceRequestRepository(db);
        var handler = new GetServiceRequestDetailQueryHandler(repo);
        var result = await handler.Handle(new(row.Id), default);
        Assert.Equal(row.Id, result.Detail.Request.Id);
        Assert.Equal(2, result.Detail.Items.Count);
        Assert.Equal(2, result.Detail.StatusHistory.Count);
        Assert.Equal(2, result.Detail.Items.Select(i => i.Id).Distinct().Count());
        Assert.Equal(2, result.Detail.StatusHistory.Select(h => h.Id).Distinct().Count());
        Assert.Empty(db.ChangeTracker.Entries());
        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(new(-1), default));

        var writable = await repo.GetByIdWithDetailsAsync(row.Id);
        Assert.NotNull(writable);
        writable.Publish();
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.Equal(ServiceRequestStatus.Open, (await db.ServiceRequests.SingleAsync()).Status);
    }
}
