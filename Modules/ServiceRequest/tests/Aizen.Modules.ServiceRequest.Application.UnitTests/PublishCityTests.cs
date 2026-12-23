using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Core.Infrastructure.Api;
using Aizen.Core.Infrastructure.Exception;
using Aizen.Modules.ServiceRequest.Application.Publication;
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

public sealed class PublishCityTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ValidatesBeforeWritingAndRechecksChangedLocation(bool concurrentEdit)
    {
        var options = new DbContextOptionsBuilder<ServiceRequestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ServiceRequestDbContext(options);
        var entity = ServiceRequestEntity.Create("SR1", 7, 5, "MECH", null, "Work", null,
            ServiceRequestPriority.Normal, null, null, "TR", "34", null, null, null, null, null);
        db.ServiceRequests.Add(entity);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var command = new PublishServiceRequestCommand(entity.Id);
        var info = Substitute.For<IAizenInfoAccessor>();
        var user = Substitute.For<IAizenUserInfoAccessor>();
        user.UserInfo.Returns(new AizenUserInfo { UserId = 7 });
        info.UserInfoAccessor.Returns(user);
        var cities = Substitute.For<IServiceRequestReferenceDataRemoteCall>();
        AizenApiResponse<SrCityValidationDto> City(string city, bool active) =>
            new(AizenResponseHeader.Success(), new SrCityValidationDto { CityCode = city, CountryCode = "TR", IsActive = active });
        cities.GetCity("TR", "34").Returns(City("34", true));
        cities.GetCity("TR", "35").Returns(City("35", false));
        var handler = new PublishServiceRequestCommandHandler(new ServiceRequestRepository(db), info,
            new(db), cities);
        var behavior = new PublishCityPreflight(db, cities);
        var entered = false;

        async Task Dispatch() => await behavior.Handle(command, async token =>
        {
            entered = true;
            Assert.Empty(db.ChangeTracker.Entries());
            await cities.Received(1).GetCity("TR", "34");
            if (concurrentEdit)
            {
                await using var other = new ServiceRequestDbContext(options);
                var row = await other.ServiceRequests.SingleAsync();
                other.Entry(row).Property(e => e.LocationCityCode).CurrentValue = "35";
                await other.SaveChangesAsync();
            }
            return (await handler.Handle(command, token))!;
        }, default);

        if (concurrentEdit)
        {
            await Assert.ThrowsAsync<AizenBusinessException>(Dispatch);
            Assert.Empty(db.Set<PublishedRequestOutbox>().Local);
            Assert.Equal(ServiceRequestStatus.Draft, (await db.ServiceRequests.SingleAsync()).Status);
        }
        else
        {
            await Dispatch();
            Assert.Equal(ServiceRequestStatus.Open, db.ServiceRequests.Local.Single().Status);
            Assert.Single(db.Set<PublishedRequestOutbox>().Local);
            await cities.Received(1).GetCity("TR", "34");
            cities.GetCity("TR", "34").Returns(City("34", false));
            await Assert.ThrowsAsync<AizenBusinessException>(() => handler.Handle(command, default));
            await Assert.ThrowsAsync<AizenBusinessException>(() => behavior.Handle(command,
                _ => throw new InvalidOperationException(), default));
        }
        Assert.True(entered);
    }

    [Fact]
    public async Task ReadByIdTracksFreshStateHonorsSoftDeleteAndPropagatesCancellation()
    {
        var options = new DbContextOptionsBuilder<ServiceRequestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ServiceRequestDbContext(options);
        var entity = ServiceRequestEntity.Create("SR2", 7, 5, "MECH", null, "Work", null,
            ServiceRequestPriority.Normal, null, null, "TR", "34", null, null, null, null, null);
        db.ServiceRequests.Add(entity);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var repo = new ServiceRequestRepository(db);
        Assert.Null(await repo.GetByIdAsync(entity.Id + 1));
        var tracked = await repo.GetByIdAsync(entity.Id);
        Assert.NotNull(tracked);
        Assert.Same(tracked, Assert.Single(db.ServiceRequests.Local));
        db.Entry(tracked).Property(e => e.IsDeleted).CurrentValue = true;
        await db.SaveChangesAsync();
        Assert.Null(await repo.GetByIdAsync(entity.Id));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repo.GetByIdAsync(entity.Id, new CancellationToken(true)));
    }
}
