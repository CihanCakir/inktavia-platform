using System.Reflection;
using Aizen.Core.Cache.Abstraction;
using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Modules.Vessel.Abstraction.Enum;
using Aizen.Modules.Vessel.Application.Command.Vessel;
using Aizen.Modules.Vessel.Domain.Entities.Vessel;
using Aizen.Modules.Vessel.Repository.Persistence;
using Aizen.Modules.Vessel.Repository.Repositories;
using Aizen.Modules.Vessel.Repository.Service;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aizen.Modules.Vessel.Repository.UnitTests;

public class ArchiveWriteTests
{
    public class User : DispatchProxy
    {
        protected override object Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
        {
            "get_UserInfoAccessor" => Create<IAizenUserInfoAccessor, User>(),
            "get_UserInfo" => new AizenUserInfo { UserId = 42 },
            _ => throw new NotSupportedException()
        };
    }
    private static VesselEntity NewVessel()
        => VesselEntity.Create(
            vesselCode: "AC-1", name: "n", slug: "ac-1", vesselTypeCode: "SAILBOAT",
            description: null, vesselUsageTypeCode: "PRIVATE", flagCountryCode: "TR",
            registrationNumber: "REG-1", mmsiNumber: "123", imoNumber: "456", callSign: "CS1",
            homeCountryCode: "TR", homeCityCode: "IST", homeDistrictCode: null, homeMarinaName: "Marina A",
            visibility: VesselVisibility.Private);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ArchiveOnlyChangesStatusAfterAccessCheck(bool owner)
    {
        var options = new DbContextOptionsBuilder<VesselDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new VesselDbContext(options);
        var boat = NewVessel();
        db.Add(boat);
        await db.SaveChangesAsync();
        var account = VesselOwnerEntity.Create(boat.Id, owner ? 42 : 12, null, VesselOwnershipRole.PrimaryOwner, true);
        account.Accept();
        db.Add(account);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var cache = DispatchProxy.Create<IAizenDistributedCache, VesselListEvictionTests.EvictionProbe>();
        var probe = (VesselListEvictionTests.EvictionProbe)cache;
        var handler = new ArchiveVesselCommandHandler(new VesselRepository(db),
            new VesselCacheInvalidationService(cache), new VesselAccessService(new VesselOwnerRepository(db)),
            DispatchProxy.Create<IAizenInfoAccessor, User>());
        var command = new ArchiveVesselCommand(boat.Id, new() { Reason = VesselArchiveReason.Sold });
        if (!owner)
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => handler.Handle(command, default));
            Assert.False(db.ChangeTracker.HasChanges());
            Assert.Empty(probe.Keys);
            return;
        }
        await handler.Handle(command, default);
        var entry = Assert.Single(db.ChangeTracker.Entries<VesselEntity>());
        Assert.True(entry.Property(x => x.IsArchived).IsModified);
        Assert.False(entry.Property(x => x.Name).IsModified);
        Assert.Equal(3, probe.Keys.Count);
        await using (var writer = new VesselDbContext(options))
        {
            var fresh = await writer.Vessels.SingleAsync();
            writer.Entry(fresh).Property(x => x.Name).CurrentValue = "New name";
            await writer.SaveChangesAsync();
        }
        await db.SaveChangesAsync();
        var saved = await db.Vessels.AsNoTracking().SingleAsync();
        Assert.Equal("New name", saved.Name);
        Assert.True(saved.IsArchived);
        Assert.NotNull(saved.ArchivedAt);
        Assert.Equal(VesselArchiveReason.Sold, saved.ArchiveReason);
        Assert.Equal(VesselStatus.Archived, saved.Status);
        Assert.False(saved.IsActive);
    }
}
