using Aizen.Modules.Vessel.Abstraction.Enum;
using Aizen.Modules.Vessel.Application.Query.Vessel.GetVesselAgentContext;
using Aizen.Modules.Vessel.Application.Query.Vessel.GetVesselOwnership;
using Aizen.Modules.Vessel.Domain.Entities.Vessel;
using Aizen.Modules.Vessel.Repository.Persistence;
using Aizen.Modules.Vessel.Repository.Repositories;
using Aizen.Modules.Vessel.Repository.Service;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.Vessel.Repository.UnitTests;

/// <summary>
/// marine-intelligence/05 decision 6 (investigate step 3): the narrow ownership-only check used by
/// ServiceRequest's internal create endpoint shares <c>VesselOwnershipPredicate</c> with
/// <see cref="GetVesselAgentContextQueryHandler"/> — this asserts the two queries agree over every
/// role × ownership-status combination, so they can never silently drift apart.
/// </summary>
public sealed class GetVesselOwnershipQueryHandlerTests
{
    private const long UserId = 42;

    private static VesselDbContext NewDb()
        => new(new DbContextOptionsBuilder<VesselDbContext>()
            .UseInMemoryDatabase($"vessel-ownership-{Guid.NewGuid():N}").Options);

    private static VesselEntity NewVessel()
        => VesselEntity.Create(
            vesselCode: "OC-1", name: "n", slug: "oc-1", vesselTypeCode: "SAILBOAT",
            description: null, vesselUsageTypeCode: "PRIVATE", flagCountryCode: "TR",
            registrationNumber: "REG-1", mmsiNumber: "123", imoNumber: "456", callSign: "CS1",
            homeCountryCode: "TR", homeCityCode: "IST", homeDistrictCode: null, homeMarinaName: "Marina A",
            visibility: VesselVisibility.Private);

    [Fact]
    public async Task SelectedLocation_RequiresTheCurrentOwnersActiveMembership()
    {
        await using var db = NewDb();
        var vessel = NewVessel();
        db.Vessels.Add(vessel);
        await db.SaveChangesAsync();
        var owner = VesselOwnerEntity.Create(vessel.Id, UserId, null, VesselOwnershipRole.CoOwner, false);
        db.VesselOwners.Add(owner);
        await db.SaveChangesAsync();
        var access = new VesselAccessService(new VesselOwnerRepository(db));

        owner.IsActive.Should().BeTrue();
        (await access.IsActiveOwnerAsync(vessel.Id, UserId)).Should().BeFalse("the invitation is pending");
        owner.Accept();
        await db.SaveChangesAsync();
        (await access.IsActiveOwnerAsync(vessel.Id, UserId)).Should().BeTrue();
        (await access.IsActiveOwnerAsync(vessel.Id, UserId + 1)).Should().BeFalse();
        (await access.IsActiveOwnerAsync(vessel.Id + 1, UserId)).Should().BeFalse();
        (await access.IsActiveOwnerAsync(vessel.Id, 0)).Should().BeFalse();

        owner.Remove();
        await db.SaveChangesAsync();
        (await access.IsActiveOwnerAsync(vessel.Id, UserId)).Should().BeFalse();
    }

    public static IEnumerable<object[]> RoleAndStatusCombinations()
    {
        foreach (var role in System.Enum.GetValues<VesselOwnershipRole>())
        foreach (var status in new[] { "active", "pending", "rejected", "removed" })
            yield return new object[] { role, status };
    }

    [Theory]
    [MemberData(nameof(RoleAndStatusCombinations))]
    public async Task AgentContextQuery_And_OwnershipQuery_Agree(VesselOwnershipRole role, string status)
    {
        var db = NewDb();
        var vessel = NewVessel();
        db.Vessels.Add(vessel);
        await db.SaveChangesAsync();

        var isPrimary = role == VesselOwnershipRole.PrimaryOwner && status == "active";
        var owner = VesselOwnerEntity.Create(vessel.Id, UserId, null, role, isPrimary);
        switch (status)
        {
            case "active": owner.Accept(); break;
            case "rejected": owner.Reject(); break;
            case "removed": owner.Remove(); break;
            // "pending": Create() without Accept() leaves it Pending already.
        }
        db.VesselOwners.Add(owner);
        await db.SaveChangesAsync();

        var contextResult = await new GetVesselAgentContextQueryHandler(db)
            .Handle(new GetVesselAgentContextQuery(vessel.Id, UserId), CancellationToken.None);
        var ownershipResult = await new GetVesselOwnershipQueryHandler(db)
            .Handle(new GetVesselOwnershipQuery(vessel.Id, UserId), CancellationToken.None);

        var contextFoundOwnership = contextResult is not null;
        contextFoundOwnership.Should().Be(ownershipResult,
            $"role={role}, status={status}: agent-context query found={contextFoundOwnership}, ownership query found={ownershipResult}");
    }

    [Fact]
    public async Task NonExistentVessel_BothReturnNotFound()
    {
        var db = NewDb();

        var contextResult = await new GetVesselAgentContextQueryHandler(db)
            .Handle(new GetVesselAgentContextQuery(999, UserId), CancellationToken.None);
        var ownershipResult = await new GetVesselOwnershipQueryHandler(db)
            .Handle(new GetVesselOwnershipQuery(999, UserId), CancellationToken.None);

        contextResult.Should().BeNull();
        ownershipResult.Should().BeFalse();
    }
}
