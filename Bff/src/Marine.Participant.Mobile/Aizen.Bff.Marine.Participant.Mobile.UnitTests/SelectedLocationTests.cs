using System.Reflection;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.Vessel;
using Aizen.Bff.Marine.Participant.Mobile.Application.Vessel;
using Aizen.Bff.Marine.Participant.Mobile.UnitTests.CargoDry;
using Aizen.Core.Infrastructure.Api;
using Aizen.Core.Infrastructure.Exception;
using Aizen.Modules.ReferenceData.Abstraction.Dto.Marina;
using Aizen.Modules.Vessel.Abstraction.Dto.Location;
using Aizen.Modules.Vessel.Abstraction.Request.Location;
using Aizen.Modules.Vessel.Abstraction.Response.Location;
using Aizen.Modules.Vessel.Abstraction.Response.Vessel;

namespace Aizen.Bff.Marine.Participant.Mobile.UnitTests;

public sealed class SelectedLocationTests
{
    public class Client : DispatchProxy
    {
        public bool Active = true;
        public bool MissingMarina;
        public bool FailedWrite;
        public bool EmptyOwnership;
        public bool EmptySelection;
        public int PageReads, Checks, Writes, Lookups;

        private static Task<AizenApiResponse<T>> Reply<T>(T body) where T : class
            => Task.FromResult(new AizenApiResponse<T>(AizenResponseHeader.Success(), body));

        protected override object Invoke(MethodInfo? method, object?[]? args)
        {
            switch (method!.Name)
            {
                case nameof(IVesselRemoteCall.GetUserVessels):
                    PageReads++;
                    // Cached page can omit a new owner or still contain a revoked one.
                    return new FakeVesselRemoteCall(Active ? 5 : 42).GetUserVessels();
                case nameof(IVesselRemoteCall.GetCurrentOwnership):
                    Assert.Equal(42L, args![0]);
                    Checks++;
                    if (EmptyOwnership) return Task.FromResult(new AizenApiResponse<CurrentVesselOwnershipResponse>());
                    return Reply(new CurrentVesselOwnershipResponse(Active));
                case nameof(IReferenceDataRemoteCall.GetMarinaById):
                    Assert.Equal(190L, args![0]);
                    Lookups++;
                    return Reply<MarinaDto>(MissingMarina ? null! : new MarinaDto { Id = 190, Name = "Test marina" });
                case nameof(IVesselRemoteCall.SetVesselSelectedLocation):
                    Writes++;
                    Assert.Equal(42L, args![0]);
                    var payload = Assert.IsType<SetVesselSelectedLocationRequest>(args[1]);
                    if (FailedWrite) return Task.FromResult(new AizenApiResponse<SetVesselSelectedLocationResponse>());
                    var selection = EmptySelection || payload.MarinaId == null ? null : new VesselSelectedLocationDto
                        { MarinaId = payload.MarinaId, MarinaName = payload.MarinaName };
                    return Reply(new SetVesselSelectedLocationResponse(selection));
                default: throw new InvalidOperationException(method.Name);
            }
        }
    }

    private static (SetMobileVesselSelectedLocationCommandHandler Handler, Client Vessel, Client Reference) Create(long? profile = 7)
    {
        var vessels = DispatchProxy.Create<IVesselRemoteCall, Client>();
        var reference = DispatchProxy.Create<IReferenceDataRemoteCall, Client>();
        return (new(new FakeParticipantProfileResolver(profile), vessels, reference), (Client)vessels, (Client)reference);
    }

    private static SetMobileVesselSelectedLocationCommand Request(long? marina = 190)
        => new(42, new SetMobileVesselSelectedLocationRequest { MarinaId = marina });

    [Fact]
    public async Task ActiveOwnerMissingFromCachedFirstPage_CanSelectMarina()
    {
        var (handler, vessel, reference) = Create();
        var result = await handler.Handle(Request(), default);
        Assert.Equal(190L, result!.MarinaId);
        Assert.Equal("Test marina", result.MarinaName);
        Assert.Equal((0, 1, 1, 1), (vessel.PageReads, vessel.Checks, vessel.Writes, reference.Lookups));
    }

    [Fact]
    public async Task StalePageWithRevokedAccess_CannotWriteOrReadMarina()
    {
        var (handler, vessel, reference) = Create();
        vessel.Active = false;
        await Assert.ThrowsAsync<AizenBusinessException>(() => handler.Handle(Request(), default));
        Assert.Equal((0, 1, 0, 0), (vessel.PageReads, vessel.Checks, vessel.Writes, reference.Lookups));
    }

    [Fact]
    public async Task MissingOwnershipReply_StopsBeforeLookupOrWrite()
    {
        var (handler, vessel, reference) = Create();
        vessel.EmptyOwnership = true;
        await Assert.ThrowsAsync<AizenBusinessException>(() => handler.Handle(Request(), default));
        Assert.Equal((1, 0, 0), (vessel.Checks, vessel.Writes, reference.Lookups));
    }

    [Fact]
    public async Task MissingSavedMarina_IsNotASuccessfulClear()
    {
        var (handler, vessel, _) = Create();
        vessel.EmptySelection = true;
        await Assert.ThrowsAsync<AizenBusinessException>(() => handler.Handle(Request(), default));
        Assert.Equal(1, vessel.Writes);
    }

    [Fact]
    public async Task NoProfile_StopsBeforeLookup()
    {
        var (handler, vessel, reference) = Create(null);
        await Assert.ThrowsAsync<AizenBusinessException>(() => handler.Handle(Request(), default));
        Assert.Equal((0, 0, 0), (vessel.Checks, vessel.Writes, reference.Lookups));
    }

    [Fact]
    public async Task UnknownMarina_DoesNotWrite()
    {
        var (handler, vessel, reference) = Create();
        reference.MissingMarina = true;
        await Assert.ThrowsAsync<AizenBusinessException>(() => handler.Handle(Request(), default));
        Assert.Equal((1, 0), (reference.Lookups, vessel.Writes));
    }

    [Fact]
    public async Task EmptySelection_ClearsOnlyOnSuccessfulWrite()
    {
        var (handler, vessel, reference) = Create();
        Assert.Null(await handler.Handle(Request(null), default));
        Assert.Equal((1, 0), (vessel.Writes, reference.Lookups));
        vessel.FailedWrite = true;
        await Assert.ThrowsAsync<AizenBusinessException>(() => handler.Handle(Request(null), default));
    }
}
