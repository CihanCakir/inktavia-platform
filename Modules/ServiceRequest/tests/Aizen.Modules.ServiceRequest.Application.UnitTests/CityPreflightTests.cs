using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Core.Infrastructure.Api;
using Aizen.Core.Infrastructure.Exception;
using Aizen.Core.Messagebus.Abstraction.Senders;
using Aizen.Core.Realtime.Abstraction.Interfaces;
using Aizen.Modules.CargoDry.Abstraction.RemoteCall;
using Aizen.Modules.Payment.Abstraction.RemoteCall;
using Aizen.Modules.ServiceRequest.Abstraction.RemoteCall;
using Aizen.Modules.ServiceRequest.Abstraction.Request.ServiceRequest;
using Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest;
using Aizen.Modules.ServiceRequest.Repository.Persistence;
using Aizen.Modules.ServiceRequest.Repository.Repositories;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Aizen.Modules.ServiceRequest.Application.UnitTests;

public sealed class CityPreflightTests
{
    private readonly IServiceRequestReferenceDataRemoteCall _cities = Substitute.For<IServiceRequestReferenceDataRemoteCall>();

    private static CreateServiceRequestCommand Command() => new(new CreateServiceRequestRequest
    {
        LocationCityCode = "34", VesselId = 8, ServiceCategoryCode = "MOTOR_MAINTENANCE", Title = "Maintenance"
    });

    private void SetCity(string code, bool active) =>
        _cities.GetCity("TR", code).Returns(new AizenApiResponse<SrCityValidationDto>(
            AizenResponseHeader.Success(), new SrCityValidationDto { CityCode = code, CountryCode = "TR", IsActive = active }));

    [Fact]
    public async Task InvalidCityStopsBeforeTransaction()
    {
        SetCity("34", false);
        var entered = false;
        await Assert.ThrowsAsync<AizenBusinessException>(() => new CreateCityPreflight(_cities).Handle(Command(),
            _ => { entered = true; throw new InvalidOperationException(); }, default));
        Assert.False(entered);
    }

    [Fact]
    public async Task OnlyMatchingCityIsReusedAndDirectCallsStillValidate()
    {
        SetCity("34", true);
        SetCity("35", false);
        var cmd = Command();
        await using var db = new ServiceRequestDbContext(new DbContextOptionsBuilder<ServiceRequestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var info = Substitute.For<IAizenInfoAccessor>();
        var users = Substitute.For<IAizenUserInfoAccessor>();
        users.UserInfo.Returns(new AizenUserInfo { UserId = 7 });
        info.UserInfoAccessor.Returns(users);
        var handler = new CreateServiceRequestCommandHandler(new ServiceRequestRepository(db), info,
            new(Substitute.For<IRealtimePublisher>()), _cities, Substitute.For<ICargoDrySupplyRemoteCall>(),
            Substitute.For<IPaymentModuleRemoteCall>(), db, Substitute.For<IAizenMessagePublisher>());
        var pipeline = new CreateCityPreflight(_cities);
        var result = await pipeline.Handle(cmd, async ct =>
        {
            await _cities.Received(1).GetCity("TR", "34");
            return (await handler.Handle(cmd, ct))!;
        }, default);
        Assert.True(result.ServiceRequest.Id > 0);
        await _cities.Received(1).GetCity("TR", "34");
        await Assert.ThrowsAsync<AizenBusinessException>(() => pipeline.Handle(cmd, async ct =>
        {
            cmd.Request.LocationCityCode = "35";
            return (await handler.Handle(cmd, ct))!;
        }, default));
        cmd.Request.LocationCityCode = "34";
        SetCity("34", false);
        await Assert.ThrowsAsync<AizenBusinessException>(() => handler.Handle(cmd, default));
        Assert.Single(db.ServiceRequests);
    }

    [Fact]
    public async Task CancellationDoesNotEnterTransaction()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new CreateCityPreflight(_cities)
            .Handle(Command(), _ => throw new InvalidOperationException(), new CancellationToken(true)));
        Assert.Empty(_cities.ReceivedCalls());
    }
}
