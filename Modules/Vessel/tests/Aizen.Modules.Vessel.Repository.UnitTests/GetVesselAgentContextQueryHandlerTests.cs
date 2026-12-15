using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Aizen.Modules.Vessel.Abstraction.Enum;
using Aizen.Modules.Vessel.Application.Query.Vessel.GetVesselAgentContext;
using Aizen.Modules.Vessel.Domain.Entities.Vessel;
using Aizen.Modules.Vessel.Repository.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.Vessel.Repository.UnitTests;

/// <summary>
/// Covers decision 2 of marine-intelligence/03: who may read a vessel through the agent. Active ownership with
/// role PrimaryOwner/CoOwner/Manager/Captain is allowed; Viewer (any status) and any non-Active status are not —
/// and a non-existent vessel looks exactly like one that exists but isn't owned this way (both <c>null</c>).
/// </summary>
public sealed class GetVesselAgentContextQueryHandlerTests
{
    private static VesselDbContext NewDb()
        => new(new DbContextOptionsBuilder<VesselDbContext>()
            .UseInMemoryDatabase($"vessel-agent-context-{System.Guid.NewGuid():N}").Options);

    private static VesselEntity NewVessel()
        => VesselEntity.Create(
            vesselCode: "AC-1", name: "n", slug: "ac-1", vesselTypeCode: "SAILBOAT",
            description: null, vesselUsageTypeCode: "PRIVATE", flagCountryCode: "TR",
            registrationNumber: "REG-1", mmsiNumber: "123", imoNumber: "456", callSign: "CS1",
            homeCountryCode: "TR", homeCityCode: "IST", homeDistrictCode: null, homeMarinaName: "Marina A",
            visibility: VesselVisibility.Private);

    private const long UserId = 42;

    [Theory]
    [InlineData(VesselOwnershipRole.PrimaryOwner)]
    [InlineData(VesselOwnershipRole.CoOwner)]
    [InlineData(VesselOwnershipRole.Manager)]
    [InlineData(VesselOwnershipRole.Captain)]
    public async Task Handle_ActiveAllowedRole_ReturnsContext(VesselOwnershipRole role)
    {
        var db = NewDb();
        var vessel = NewVessel();
        db.Vessels.Add(vessel);
        await db.SaveChangesAsync();

        var owner = VesselOwnerEntity.Create(vessel.Id, UserId, null, role, isPrimary: role == VesselOwnershipRole.PrimaryOwner);
        owner.Accept();
        db.VesselOwners.Add(owner);
        await db.SaveChangesAsync();

        var result = await new GetVesselAgentContextQueryHandler(db)
            .Handle(new GetVesselAgentContextQuery(vessel.Id, UserId), CancellationToken.None);

        result.Should().NotBeNull();
        result!.VesselId.Should().Be(vessel.Id);
    }

    [Fact]
    public async Task Handle_ActiveViewerRole_ReturnsNull()
    {
        var db = NewDb();
        var vessel = NewVessel();
        db.Vessels.Add(vessel);
        await db.SaveChangesAsync();

        var owner = VesselOwnerEntity.Create(vessel.Id, UserId, null, VesselOwnershipRole.Viewer, isPrimary: false);
        owner.Accept();
        db.VesselOwners.Add(owner);
        await db.SaveChangesAsync();

        var result = await new GetVesselAgentContextQueryHandler(db)
            .Handle(new GetVesselAgentContextQuery(vessel.Id, UserId), CancellationToken.None);

        result.Should().BeNull();
    }

    [Fact]
    public async Task Handle_PendingAllowedRole_ReturnsNull()
    {
        var db = NewDb();
        var vessel = NewVessel();
        db.Vessels.Add(vessel);
        await db.SaveChangesAsync();

        var owner = VesselOwnerEntity.Create(vessel.Id, UserId, null, VesselOwnershipRole.CoOwner, isPrimary: false);
        db.VesselOwners.Add(owner); // still Pending — Create() without isPrimary leaves it Pending
        await db.SaveChangesAsync();

        var result = await new GetVesselAgentContextQueryHandler(db)
            .Handle(new GetVesselAgentContextQuery(vessel.Id, UserId), CancellationToken.None);

        result.Should().BeNull();
    }

    [Fact]
    public async Task Handle_RejectedAllowedRole_ReturnsNull()
    {
        var db = NewDb();
        var vessel = NewVessel();
        db.Vessels.Add(vessel);
        await db.SaveChangesAsync();

        var owner = VesselOwnerEntity.Create(vessel.Id, UserId, null, VesselOwnershipRole.Manager, isPrimary: false);
        owner.Reject();
        db.VesselOwners.Add(owner);
        await db.SaveChangesAsync();

        var result = await new GetVesselAgentContextQueryHandler(db)
            .Handle(new GetVesselAgentContextQuery(vessel.Id, UserId), CancellationToken.None);

        result.Should().BeNull();
    }

    [Fact]
    public async Task Handle_RemovedAllowedRole_ReturnsNull()
    {
        var db = NewDb();
        var vessel = NewVessel();
        db.Vessels.Add(vessel);
        await db.SaveChangesAsync();

        var owner = VesselOwnerEntity.Create(vessel.Id, UserId, null, VesselOwnershipRole.Captain, isPrimary: true);
        owner.Remove();
        db.VesselOwners.Add(owner);
        await db.SaveChangesAsync();

        var result = await new GetVesselAgentContextQueryHandler(db)
            .Handle(new GetVesselAgentContextQuery(vessel.Id, UserId), CancellationToken.None);

        result.Should().BeNull();
    }

    [Fact]
    public async Task Handle_VesselDoesNotExist_ReturnsNull()
    {
        var db = NewDb();

        var result = await new GetVesselAgentContextQueryHandler(db)
            .Handle(new GetVesselAgentContextQuery(999, UserId), CancellationToken.None);

        result.Should().BeNull();
    }

    [Fact]
    public async Task Handle_VesselExistsButNotOwnedByThisUser_ReturnsNull_SameAsNonExistent()
    {
        var db = NewDb();
        var vessel = NewVessel();
        db.Vessels.Add(vessel);
        await db.SaveChangesAsync();

        var owner = VesselOwnerEntity.Create(vessel.Id, UserId + 1, null, VesselOwnershipRole.PrimaryOwner, isPrimary: true);
        db.VesselOwners.Add(owner);
        await db.SaveChangesAsync();

        var ownedByOther = await new GetVesselAgentContextQueryHandler(db)
            .Handle(new GetVesselAgentContextQuery(vessel.Id, UserId), CancellationToken.None);
        var nonExistent = await new GetVesselAgentContextQueryHandler(db)
            .Handle(new GetVesselAgentContextQuery(999, UserId), CancellationToken.None);

        ownedByOther.Should().BeNull();
        nonExistent.Should().BeNull();
    }

    [Fact]
    public async Task Handle_Found_MapsSpecificationAndEngines()
    {
        var db = NewDb();
        var vessel = NewVessel();
        db.Vessels.Add(vessel);
        await db.SaveChangesAsync();

        var owner = VesselOwnerEntity.Create(vessel.Id, UserId, null, VesselOwnershipRole.PrimaryOwner, isPrimary: true);
        db.VesselOwners.Add(owner);

        var spec = VesselSpecificationEntity.Create(
            vessel.Id, brand: "Beneteau", model: "Oceanis", productionYear: 2018,
            lengthValue: 12.5m, lengthUnitCode: "M",
            beamValue: null, beamUnitCode: null, draftValue: null, draftUnitCode: null,
            weightValue: null, weightUnitCode: null, cabinCount: null, bedCount: null, bathroomCount: null,
            hullMaterialCode: "FIBERGLASS", fuelCapacityValue: null, fuelCapacityUnitCode: null,
            waterCapacityValue: null, waterCapacityUnitCode: null);
        db.VesselSpecifications.Add(spec);

        var engine = VesselEngineEntity.Create(
            vessel.Id, engineName: "Main", engineTypeCode: "INBOARD", fuelTypeCode: "DIESEL",
            brand: "Volvo Penta", model: "D2-50", serialNumber: "SN-SECRET", horsePower: 50, productionYear: 2018,
            isPrimary: true);
        db.VesselEngines.Add(engine);
        await db.SaveChangesAsync();

        var result = await new GetVesselAgentContextQueryHandler(db)
            .Handle(new GetVesselAgentContextQuery(vessel.Id, UserId), CancellationToken.None);

        result.Should().NotBeNull();
        result!.Brand.Should().Be("Beneteau");
        result.Model.Should().Be("Oceanis");
        result.ProductionYear.Should().Be(2018);
        result.LengthValue.Should().Be(12.5m);
        result.LengthUnitCode.Should().Be("M");
        result.HullMaterialCode.Should().Be("FIBERGLASS");
        result.HomeCityCode.Should().Be("IST");
        result.HomeMarinaName.Should().Be("Marina A");
        result.Engines.Should().ContainSingle();
        var engineDto = result.Engines.Single();
        engineDto.EngineTypeCode.Should().Be("INBOARD");
        engineDto.FuelTypeCode.Should().Be("DIESEL");
        engineDto.Brand.Should().Be("Volvo Penta");
        engineDto.Model.Should().Be("D2-50");
        engineDto.HorsePower.Should().Be(50);
        engineDto.IsPrimary.Should().BeTrue();
    }

    [Fact]
    public void ResponseDto_HasNoForbiddenField()
    {
        // Exact property names only — VesselTypeCode/LengthUnitCode/HullMaterialCode/HomeCityCode are
        // legitimate reference-data codes, not identifiers of the boat or its owner.
        var forbidden = new[]
        {
            "Name", "VesselCode", "Slug", "RegistrationNumber", "MmsiNumber", "ImoNumber", "CallSign",
            "SerialNumber", "Latitude", "Longitude", "OwnerUserId", "UserId", "Documents", "Media"
        };

        var dtoTypes = new[] { typeof(Abstraction.Response.AgentContext.VesselAgentContextResponse), typeof(Abstraction.Response.AgentContext.VesselAgentEngineDto) };
        foreach (var dtoType in dtoTypes)
        {
            var propertyNames = dtoType.GetProperties().Select(p => p.Name).ToArray();
            foreach (var bad in forbidden)
            {
                propertyNames.Should().NotContain(bad, $"{dtoType.Name} must not expose the forbidden field \"{bad}\"");
            }
        }
    }
}
