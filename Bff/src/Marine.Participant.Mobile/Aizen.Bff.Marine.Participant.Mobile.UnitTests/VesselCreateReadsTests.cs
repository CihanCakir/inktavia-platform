using System.Reflection;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.Vessel;
using Aizen.Bff.Marine.Participant.Mobile.Application.Vessel;
using Aizen.Bff.Marine.Participant.Mobile.UnitTests.CargoDry;
using Aizen.Core.Infrastructure.Api;
using Aizen.Modules.Vessel.Abstraction.Dto.Vessel;
using Aizen.Modules.Vessel.Abstraction.Response.Vessel;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aizen.Bff.Marine.Participant.Mobile.UnitTests;

public sealed class VesselCreateReadsTests
{
    public class Client : DispatchProxy
    {
        public List<string> Calls { get; } = [];
        public bool Legacy;
        private static Task<AizenApiResponse<T>> Reply<T>(T body) where T : class
            => Task.FromResult(new AizenApiResponse<T>(AizenResponseHeader.Success(), body));

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            Calls.Add(method!.Name);
            var vessel = new VesselDto { Id = 9, VesselCode = "V9", Name = "Bay", VesselTypeCode = "SAIL" };
            switch (method.Name)
            {
                case "CreateVessel":
                    if (Legacy) vessel.Id = 0;
                    return Reply(new CreateVesselResponse(vessel));
                case "GetVesselByCode": return Reply(new GetVesselByCodeResponse(vessel));
                case "UpsertSpecification": throw new InvalidOperationException("enrichment unavailable");
                case "GetVesselDetail":
                    vessel.Name = "Persisted";
                    return Reply(new GetVesselDetailResponse(new VesselDetailDto { Vessel = vessel }));
                default: throw new InvalidOperationException(method.Name);
            }
        }
    }

    private static async Task<(MobileVesselDetailDto Created, List<string> Calls)> Run(bool legacy = false, bool spec = false)
    {
        var vessel = DispatchProxy.Create<IVesselRemoteCall, Client>();
        ((Client)vessel).Legacy = legacy;
        var handler = new CreateMobileVesselCommandHandler(new FakeParticipantProfileResolver(5), vessel,
            DispatchProxy.Create<IReferenceDataRemoteCall, Client>(), NullLogger<CreateMobileVesselCommandHandler>.Instance);
        var dto = await handler.Handle(new CreateMobileVesselCommand(new CreateMobileVesselRequest
        {
            Core = new() { Name = "Bay", VesselTypeCode = "SAIL" },
            Spec = spec ? new MobileVesselSpecInput { LengthMeters = 7 } : null
        }), default);
        return (dto!, ((Client)vessel).Calls);
    }

    [Fact]
    public async Task PlainCreateUsesAuthoritativeResponse()
    {
        var result = await Run();
        Assert.Equal(9, result.Created.Id);
        Assert.Equal("Bay", result.Created.Name);
        Assert.Equal(new[] { "CreateVessel" }, result.Calls);
    }

    [Fact]
    public async Task RollingUpgradeStillResolvesLegacyId()
    {
        var result = await Run(legacy: true);
        Assert.Equal(9, result.Created.Id);
        Assert.Equal(new[] { "CreateVessel", "GetVesselByCode", "GetVesselDetail" }, result.Calls);
    }

    [Fact]
    public async Task EnrichmentStillReadsBackPersistedStateEvenAfterFailure()
    {
        var result = await Run(spec: true);
        Assert.Equal("Persisted", result.Created.Name);
        Assert.Equal(new[] { "CreateVessel", "UpsertSpecification", "GetVesselDetail" }, result.Calls);
    }
}
