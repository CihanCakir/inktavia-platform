using System.Net;
using Aizen.Core.Infrastructure.Api;
using Aizen.Core.Messagebus.Abstraction.Senders;
using Aizen.Core.Realtime.Abstraction.Interfaces;
using Aizen.Modules.ServiceRequest.Abstraction.Constants;
using Aizen.Modules.ServiceRequest.Abstraction.RemoteCall;
using Aizen.Modules.ServiceRequest.Abstraction.RemoteCall.Requests;
using Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest.CreateMarineIntelligenceServiceRequest;
using Aizen.Modules.ServiceRequest.Application.Realtime;
using Aizen.Modules.ServiceRequest.Repository.Persistence;
using Aizen.Modules.ServiceRequest.Repository.Repositories;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Refit;

namespace Aizen.Modules.ServiceRequest.Application.UnitTests;

/// <summary>
/// marine-intelligence/05 decision 6: the internal create endpoint's own command — idempotent replay, the
/// independent CARGODRY_SUPPLY guard, and the vessel-ownership outcome mapping (404 not owned, 503 unreachable,
/// never 5xx for a business rule).
/// </summary>
public sealed class CreateMarineIntelligenceServiceRequestCommandHandlerTests
{
    private const long OwnerUserId = 42;
    private const long VesselId = 7;

    private sealed class Fixture
    {
        public ServiceRequestDbContext Db { get; }
        public ServiceRequestRepository Repository { get; }
        public IServiceRequestVesselRemoteCall Vessel { get; } = Substitute.For<IServiceRequestVesselRemoteCall>();
        public IServiceRequestReferenceDataRemoteCall ReferenceData { get; } = Substitute.For<IServiceRequestReferenceDataRemoteCall>();
        public IAizenMessagePublisher MessagePublisher { get; } = Substitute.For<IAizenMessagePublisher>();
        public CreateMarineIntelligenceServiceRequestCommandHandler Handler { get; }

        public Fixture()
        {
            Db = new ServiceRequestDbContext(new DbContextOptionsBuilder<ServiceRequestDbContext>()
                .UseInMemoryDatabase($"sr-mi-create-{Guid.NewGuid():N}").Options);
            Repository = new ServiceRequestRepository(Db);
            var realtimePublisher = new ServiceRequestRealtimePublisher(Substitute.For<IRealtimePublisher>());
            Handler = new CreateMarineIntelligenceServiceRequestCommandHandler(
                Repository, Db, Vessel, ReferenceData, realtimePublisher, MessagePublisher);

            ReferenceData.GetCity(Arg.Any<string>(), Arg.Any<string>())
                .Returns(new AizenApiResponse<SrCityValidationDto>(
                    AizenResponseHeader.Success(), new SrCityValidationDto { CityCode = "IST", CountryCode = "TR", IsActive = true }));
        }

        public void VesselIsOwned()
        {
            IApiResponse response = new ApiResponse<object>(new HttpResponseMessage(HttpStatusCode.NoContent), null, new RefitSettings());
            Vessel.CheckOwnershipAsync(Arg.Any<VesselOwnershipCheckRemoteCallRequest>(), Arg.Any<CancellationToken>()).Returns(response);
        }

        public void VesselNotOwned()
        {
            IApiResponse response = new ApiResponse<object>(new HttpResponseMessage(HttpStatusCode.NotFound), null, new RefitSettings());
            Vessel.CheckOwnershipAsync(Arg.Any<VesselOwnershipCheckRemoteCallRequest>(), Arg.Any<CancellationToken>()).Returns(response);
        }
    }

    private static CreateMarineIntelligenceServiceRequestCommand Command(Guid? key = null, string category = "MOTOR_MAINTENANCE") =>
        new(OwnerUserId, VesselId, category, "Engine service", "Please check", "Normal", "IST", "Marina A",
            key ?? Guid.NewGuid(), sourceRunId: 101);

    [Fact]
    public async Task Create_OwnedVessel_CreatesAndPublishes()
    {
        var f = new Fixture();
        f.VesselIsOwned();

        var result = await f.Handler.Handle(Command(), CancellationToken.None);

        result!.Outcome.Should().Be(CreateMarineIntelligenceServiceRequestOutcome.Created);
        var sr = f.Db.ServiceRequests.Single();
        sr.Status.Should().Be(Abstraction.Enum.ServiceRequestStatus.Open);
        sr.Source.Should().Be("marine-intelligence");
        sr.SourceReference.Should().Be(101);
        await f.MessagePublisher.Received(1).PublishAsync(Arg.Any<Abstraction.Message.ServiceRequestPublishedMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_VesselNotOwned_Returns404Outcome_NoSrCreated()
    {
        var f = new Fixture();
        f.VesselNotOwned();

        var result = await f.Handler.Handle(Command(), CancellationToken.None);

        result!.Outcome.Should().Be(CreateMarineIntelligenceServiceRequestOutcome.VesselNotOwned);
        f.Db.ServiceRequests.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_VesselCheckUnreachable_Returns503Outcome_Never404_NoSrCreated()
    {
        var f = new Fixture();
        f.Vessel.CheckOwnershipAsync(Arg.Any<VesselOwnershipCheckRemoteCallRequest>(), Arg.Any<CancellationToken>())
            .Returns<IApiResponse>(_ => throw new HttpRequestException("network down"));

        var result = await f.Handler.Handle(Command(), CancellationToken.None);

        result!.Outcome.Should().Be(CreateMarineIntelligenceServiceRequestOutcome.VesselCheckUnavailable);
        f.Db.ServiceRequests.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_CargoDrySupplyCategory_IsRejected_IndependentlyOfMisAssessment()
    {
        var f = new Fixture();
        f.VesselIsOwned();

        var result = await f.Handler.Handle(Command(category: ServiceRequestServiceCategoryCodes.CargoDrySupply), CancellationToken.None);

        result!.Outcome.Should().Be(CreateMarineIntelligenceServiceRequestOutcome.ValidationFailed);
        result.ErrorCode.Should().Be("category-not-allowed");
        f.Db.ServiceRequests.Should().BeEmpty();
        await f.Vessel.DidNotReceiveWithAnyArgs().CheckOwnershipAsync(default!, default);
    }

    [Fact]
    public async Task Create_SameIdempotencyKeyTwice_OneSr_OnePublishEvent()
    {
        var f = new Fixture();
        f.VesselIsOwned();
        var key = Guid.NewGuid();

        var first = await f.Handler.Handle(Command(key), CancellationToken.None);
        var second = await f.Handler.Handle(Command(key), CancellationToken.None);

        first!.Outcome.Should().Be(CreateMarineIntelligenceServiceRequestOutcome.Created);
        second!.Outcome.Should().Be(CreateMarineIntelligenceServiceRequestOutcome.Created);
        second.ServiceRequestId.Should().Be(first.ServiceRequestId);
        f.Db.ServiceRequests.Should().ContainSingle();
        await f.MessagePublisher.Received(1).PublishAsync(Arg.Any<Abstraction.Message.ServiceRequestPublishedMessage>(), Arg.Any<CancellationToken>());
        // The ownership check only happens on the first attempt — a replay of an already-published SR skips it.
        await f.Vessel.Received(1).CheckOwnershipAsync(Arg.Any<VesselOwnershipCheckRemoteCallRequest>(), Arg.Any<CancellationToken>());
    }
}
