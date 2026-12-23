using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Core.Infrastructure.Exception;
using Aizen.Core.Messagebus.Abstraction.Senders;
using Aizen.Core.Realtime.Abstraction.Interfaces;
using Aizen.Modules.ServiceRequest.Abstraction.Enum;
using Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest;
using Aizen.Modules.ServiceRequest.Domain.Entities.ServiceRequest;
using Aizen.Modules.ServiceRequest.Domain.Interface.Repository;
using NSubstitute;
using Aizen.Modules.ServiceRequest.Repository.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.ServiceRequest.Application.UnitTests;

public sealed class CancelAccessTests : IDisposable
{
    private readonly ServiceRequestDbContext _db = new(new DbContextOptionsBuilder<ServiceRequestDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    public void Dispose() => _db.Dispose();
    private readonly IServiceRequestRepository _repository = Substitute.For<IServiceRequestRepository>();
    private readonly IAizenMessagePublisher _bus = Substitute.For<IAizenMessagePublisher>();
    private readonly IRealtimePublisher _live = Substitute.For<IRealtimePublisher>();

    private CancelServiceRequestCommandHandler Handler(long userId)
    {
        var info = Substitute.For<IAizenInfoAccessor>();
        var users = Substitute.For<IAizenUserInfoAccessor>();
        users.UserInfo.Returns(new AizenUserInfo { UserId = userId });
        info.UserInfoAccessor.Returns(users);
        return new(_repository, info, new(_live), _bus, new(_db));
    }

    private ServiceRequestEntity Seed()
    {
        var entity = ServiceRequestEntity.Create("TEST", 7, 5, "MECH", null, "Service", null,
            ServiceRequestPriority.Normal, null, null, "TR", "IST", null, null, null, null, null);
        entity.Publish();
        _repository.GetByIdAsync(42, Arg.Any<CancellationToken>()).Returns(entity);
        return entity;
    }

    [Fact]
    public async Task RejectsOtherOwnersBeforeAnySideEffects()
    {
        var entity = Seed();
        var error = await Assert.ThrowsAsync<AizenBusinessException>(() => Handler(8).Handle(new(42, new()) { RequireOwner = true }, default));
        Assert.Equal("Service request not found.", error.Message);
        Assert.Equal(ServiceRequestStatus.Open, entity.Status);
        _repository.DidNotReceive().Update(entity);
        Assert.Empty(_bus.ReceivedCalls());
        Assert.Empty(_live.ReceivedCalls());
    }

    [Fact]
    public async Task MissingRequestDoesNotRevealExistence()
    {
        var error = await Assert.ThrowsAsync<AizenBusinessException>(() => Handler(7).Handle(new(42, new()) { RequireOwner = true }, default));
        Assert.Equal("Service request not found.", error.Message);
    }

    [Fact]
    public async Task ExistingAdminRouteRetainsItsBehavior()
    {
        var entity = Seed();
        await Handler(8).Handle(new(42, new()), default);
        Assert.Equal(ServiceRequestStatus.Cancelled, entity.Status);
    }

    [Fact]
    public async Task OwnerCancelsFromSingleTrackedRow()
    {
        var entity = Seed();
        await Handler(7).Handle(new(42, new()) { RequireOwner = true }, default);
        Assert.Equal(ServiceRequestStatus.Cancelled, entity.Status);
        await _repository.Received(1).GetByIdAsync(42, Arg.Any<CancellationToken>());
        _repository.DidNotReceive().Update(entity);
        Assert.Single(_bus.ReceivedCalls());
        Assert.Empty(_live.ReceivedCalls());
    }
}
