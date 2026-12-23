using Aizen.Modules.ServiceRequest.Abstraction.Enum;
using Aizen.Modules.ServiceRequest.Domain.Entities.ServiceRequest;
using Aizen.Modules.ServiceRequest.Repository.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.ServiceRequest.Application.UnitTests;

public sealed class DateNormalizationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InsertAndUpdateConvertOnlyLocalDateTimes(bool useAsync)
    {
        var opts = new DbContextOptionsBuilder<ServiceRequestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ServiceRequestDbContext(opts);
        var local = new DateTime(2026, 7, 6, 12, 15, 0, DateTimeKind.Local);
        var unspecified = DateTime.SpecifyKind(local.AddDays(1), DateTimeKind.Unspecified);
        var entity = ServiceRequestEntity.Create("SRT", 7, 5, "MECH", null, "Work", null,
            ServiceRequestPriority.Normal, local, unspecified, null, null, null, null, null, null, null);
        db.ServiceRequests.Add(entity);
        if (useAsync) await db.SaveChangesAsync(); else db.SaveChanges();
        Assert.Equal(local.ToUniversalTime(), entity.RequestedStartDate);
        Assert.Equal(DateTimeKind.Utc, entity.RequestedStartDate!.Value.Kind);
        Assert.Equal(unspecified, entity.RequestedEndDate);
        Assert.Equal(DateTimeKind.Unspecified, entity.RequestedEndDate!.Value.Kind);
        db.Entry(entity).Property(x => x.RequestedStartDate).CurrentValue = local.AddHours(2);
        db.Entry(entity).Property(x => x.RequestedEndDate).CurrentValue = null;
        if (useAsync) await db.SaveChangesAsync(); else db.SaveChanges();
        db.ChangeTracker.Clear();
        var stored = await db.ServiceRequests.SingleAsync();
        Assert.Equal(local.AddHours(2).ToUniversalTime(), stored.RequestedStartDate);
        Assert.Equal(DateTimeKind.Utc, stored.RequestedStartDate!.Value.Kind);
        Assert.Null(stored.RequestedEndDate);
        Assert.Equal("Work", stored.Title);
    }

    [Fact]
    public void SameTicksAreCorrectedRegardlessOfHostTimeZone()
    {
        using var db = new ServiceRequestDbContext(new DbContextOptionsBuilder<ServiceRequestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var local = new DateTime(2026, 7, 6, 12, 15, 0, DateTimeKind.Local);
        var entity = ServiceRequestEntity.Create("SRT", 7, 5, "MECH", null, "Work", null,
            ServiceRequestPriority.Normal, local, null, null, null, null, null, null, null, null);
        db.ServiceRequests.Add(entity);
        var field = db.Entry(entity).Property(nameof(entity.RequestedStartDate));
        ServiceRequestDbContext.SetUtc(field, DateTime.SpecifyKind(local, DateTimeKind.Utc));
        Assert.Equal(local.Ticks, entity.RequestedStartDate!.Value.Ticks);
        Assert.Equal(DateTimeKind.Utc, entity.RequestedStartDate!.Value.Kind);
        Assert.Equal(EntityState.Added, db.Entry(entity).State);
    }

    [PublicationPostgresTests.SocketFact]
    public async Task PostgresRoundTripPreservesInstantOnInsertAndUpdate()
    {
        var suffix = Environment.GetEnvironmentVariable("SR_OUTBOX_POSTGRES");
        Assert.Matches("^[a-z]{1,16}$", suffix!);
        var options = new DbContextOptionsBuilder<ServiceRequestDbContext>()
            .UseNpgsql($"Host=/var/run/postgresql;Database=sr_dates_{suffix}_{Guid.NewGuid():N};Username=postgres;Pooling=false").Options;
        await using var db = new ServiceRequestDbContext(options);
        Assert.False((await db.Database.GetAppliedMigrationsAsync()).Any());
        await db.Database.MigrateAsync();
        var local = new DateTime(2026, 7, 6, 12, 15, 0, DateTimeKind.Local);
        var entity = ServiceRequestEntity.Create("SRT", 7, 5, "MECH", null, "Work", null,
            ServiceRequestPriority.Normal, local, null, null, null, null, null, null, null, null);
        db.ServiceRequests.Add(entity);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var persisted = await db.ServiceRequests.SingleAsync();
        Assert.Equal(local.ToUniversalTime(), persisted.RequestedStartDate);
        Assert.Equal(DateTimeKind.Utc, persisted.RequestedStartDate!.Value.Kind);
        db.Entry(persisted).Property(e => e.RequestedStartDate).CurrentValue = local.AddHours(1);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var edited = await db.ServiceRequests.SingleAsync();
        Assert.Equal(local.AddHours(1).ToUniversalTime(), edited.RequestedStartDate);
        Assert.Equal(DateTimeKind.Utc, edited.RequestedStartDate!.Value.Kind);
    }
}
