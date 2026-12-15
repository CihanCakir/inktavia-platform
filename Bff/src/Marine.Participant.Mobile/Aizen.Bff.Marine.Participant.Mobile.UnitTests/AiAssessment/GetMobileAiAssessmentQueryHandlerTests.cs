using Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.UnitTests.CargoDry;
using FluentAssertions;
using Microsoft.AspNetCore.Http;

namespace Aizen.Bff.Marine.Participant.Mobile.UnitTests.AiAssessment;

/// <summary>bff-marine-mobile/01 decisions 2, 4, 7 — polling: 404 passthrough, category-name resolution, and
/// freeing the active-run slot once a poll observes a terminal status.</summary>
public sealed class GetMobileAiAssessmentQueryHandlerTests
{
    private static GetMobileAiAssessmentQueryHandler BuildHandler(
        FakeMarineIntelligenceRemoteCall mi, FakeMobileAiStartRateLimiter rateLimiter,
        FakeMobileAiCategoryNameResolver? categoryNames = null)
    {
        var reader = new MobileAiAssessmentReader(
            mi, rateLimiter, categoryNames ?? new FakeMobileAiCategoryNameResolver(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<MobileAiAssessmentReader>.Instance);

        return new GetMobileAiAssessmentQueryHandler(
            new FakeParticipantProfileResolver(profileId: 100),
            new FakeParticipantIdentityHolder(userId: 7, profileId: 100),
            reader,
            new HttpContextAccessor { HttpContext = new DefaultHttpContext() });
    }

    [Fact]
    public async Task NotFound_IsRejectedWith404_UsingTheAssessmentNotFoundCode()
    {
        var mi = new FakeMarineIntelligenceRemoteCall { GetResponse = await MiApiResponseFactory.NotFoundAsync<MiGetAssessmentResponseDto>() };
        var handler = BuildHandler(mi, new FakeMobileAiStartRateLimiter());

        var act = () => handler.Handle(new GetMobileAiAssessmentQuery(999), CancellationToken.None);

        var ex = await act.Should().ThrowAsync<MobileAiAssessmentException>();
        ex.Which.HttpStatusCode.Should().Be(404);
        ex.Which.Code.Should().Be("assessment-not-found");
    }

    [Fact]
    public async Task TerminalStatus_FreesTheActiveRunSlot()
    {
        var mi = new FakeMarineIntelligenceRemoteCall
        {
            GetResponse = MiApiResponseFactory.Success(new MiGetAssessmentResponseDto(5, 55, DateTime.UtcNow, "Failed", null, null, "vessel-not-owned", null)),
        };
        var rateLimiter = new FakeMobileAiStartRateLimiter();

        var handler = BuildHandler(mi, rateLimiter);
        var result = await handler.Handle(new GetMobileAiAssessmentQuery(5), CancellationToken.None);

        result!.Status.Should().Be("failed");
        rateLimiter.TerminalRunIds.Should().Contain(5);
    }

    [Fact]
    public async Task ProcessingStatus_DoesNotFreeTheActiveRunSlot()
    {
        var mi = new FakeMarineIntelligenceRemoteCall
        {
            GetResponse = MiApiResponseFactory.Success(new MiGetAssessmentResponseDto(5, 55, DateTime.UtcNow, "Running", null, null, null, null)),
        };
        var rateLimiter = new FakeMobileAiStartRateLimiter();

        var handler = BuildHandler(mi, rateLimiter);
        await handler.Handle(new GetMobileAiAssessmentQuery(5), CancellationToken.None);

        rateLimiter.TerminalRunIds.Should().BeEmpty();
    }

    /// <summary>bff-marine-mobile/01 follow-up: VesselId/CreatedAtUtc now come straight from MI's own response
    /// — no BFF-side cache involved.</summary>
    [Fact]
    public async Task VesselIdAndCreatedAtUtc_ComeStraightFromTheModuleResponse()
    {
        var createdAt = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var mi = new FakeMarineIntelligenceRemoteCall
        {
            GetResponse = MiApiResponseFactory.Success(new MiGetAssessmentResponseDto(5, 77, createdAt, "Running", null, null, null, null)),
        };

        var handler = BuildHandler(mi, new FakeMobileAiStartRateLimiter());
        var result = await handler.Handle(new GetMobileAiAssessmentQuery(5), CancellationToken.None);

        result!.VesselId.Should().Be(77);
        result.CreatedAtUtc.Should().Be(createdAt);
    }

    [Fact]
    public async Task AssessmentWithCategory_ResolvesTheDisplayName()
    {
        var module = new MiGetAssessmentResponseDto(
            5, 55, DateTime.UtcNow, "AwaitingApproval", null,
            new MiAssessmentDto(1, "en", null, "MOTOR_MAINTENANCE", null, null, null,
                new MiProposalDto("t", null, "MOTOR_MAINTENANCE", "Normal", null, null), false, null, 1, null, null),
            null, null);
        var mi = new FakeMarineIntelligenceRemoteCall { GetResponse = MiApiResponseFactory.Success(module) };
        var categoryNames = new FakeMobileAiCategoryNameResolver { FixedName = "Motor Maintenance" };

        var handler = BuildHandler(mi, new FakeMobileAiStartRateLimiter(), categoryNames);
        var result = await handler.Handle(new GetMobileAiAssessmentQuery(5), CancellationToken.None);

        result!.Category!.Name.Should().Be("Motor Maintenance");
    }
}
