using Aizen.Modules.Vessel.Abstraction.Dto.Vessel;
using System.Reflection;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.Vessel;
using Aizen.Bff.Marine.Participant.Mobile.Application.Vessel;
using Aizen.Bff.Marine.Participant.Mobile.UnitTests.CargoDry;
using Aizen.Core.Infrastructure.Api;
using Aizen.Core.Infrastructure.Exception;
using Aizen.Modules.Vessel.Abstraction.Response.Vessel;

namespace Aizen.Bff.Marine.Participant.Mobile.UnitTests;

public sealed class ArchiveOwnershipTests
{
    public class Client : DispatchProxy
    {
        public bool? Active = true;
        public List<string> Calls = new();

        private static Task<AizenApiResponse<T>> Reply<T>(T body) where T : class
            => Task.FromResult(new AizenApiResponse<T>(AizenResponseHeader.Success(), body));

        protected override object Invoke(MethodInfo? method, object?[]? args)
        {
            Calls.Add(method!.Name);
            Assert.Equal(42L, args![0]);
            return method.Name switch
            {
                nameof(IVesselRemoteCall.GetCurrentOwnership) => Active.HasValue
                    ? Reply(new CurrentVesselOwnershipResponse(Active.Value))
                    : Task.FromResult(new AizenApiResponse<CurrentVesselOwnershipResponse>()),
                nameof(IVesselRemoteCall.ArchiveVessel) => Reply(new ArchiveVesselResponse(42, true, DateTime.UtcNow, null)),
                nameof(IVesselRemoteCall.GetVesselDetail) => Reply(new GetVesselDetailResponse(
                    new VesselDetailDto { Vessel = new VesselDto { Id = 42, Name = "Boat", IsArchived = true } })),
                _ => throw new InvalidOperationException("Unexpected remote call")
            };
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public async Task RefusedOrMissingOwnershipCannotWrite(bool? owned)
    {
        var api = DispatchProxy.Create<IVesselRemoteCall, Client>();
        ((Client)api).Active = owned;
        var handler = new ArchiveMobileVesselCommandHandler(new FakeParticipantProfileResolver(7), api);
        await Assert.ThrowsAsync<AizenBusinessException>(() =>
            handler.Handle(new ArchiveMobileVesselCommand(42, new()), default));
        Assert.Equal(new[] { nameof(IVesselRemoteCall.GetCurrentOwnership) }, ((Client)api).Calls);
    }

    [Fact]
    public async Task ActiveOwnerCanArchiveWithoutListingTheFirstPage()
    {
        var api = DispatchProxy.Create<IVesselRemoteCall, Client>();
        var handler = new ArchiveMobileVesselCommandHandler(new FakeParticipantProfileResolver(7), api);
        var result = await handler.Handle(new ArchiveMobileVesselCommand(42, new()), default);
        Assert.Equal(42, result!.Id);
        Assert.Equal(new[] { nameof(IVesselRemoteCall.GetCurrentOwnership),
            nameof(IVesselRemoteCall.ArchiveVessel), nameof(IVesselRemoteCall.GetVesselDetail) }, ((Client)api).Calls);
    }
}
