using Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Aizen.Bff.Marine.Participant.Mobile.UnitTests.CargoDry;
using FluentAssertions;
using Microsoft.AspNetCore.Http;

namespace Aizen.Bff.Marine.Participant.Mobile.UnitTests.AiAssessment;

/// <summary>bff-marine-mobile/01 decisions 3–4, 8: the vessel pre-check, the rate limit, and language fallback.</summary>
public sealed class StartMobileAiAssessmentCommandHandlerTests
{
    private const long OwnedVesselId = 42;

    private static StartMobileAiAssessmentCommandHandler BuildHandler(
        long[] ownedVesselIds, FakeMobileAiStartRateLimiter? rateLimiter = null,
        FakeMarineIntelligenceRemoteCall? mi = null, string? acceptLanguage = null)
    {
        mi ??= new FakeMarineIntelligenceRemoteCall { StartResponse = MiApiResponseFactory.Accepted(new MiRunRefDto(101)) };
        var httpContextAccessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        if (acceptLanguage is not null)
            httpContextAccessor.HttpContext.Request.Headers.AcceptLanguage = acceptLanguage;

        return new StartMobileAiAssessmentCommandHandler(
            new FakeParticipantProfileResolver(profileId: 100),
            new FakeParticipantIdentityHolder(userId: 7, profileId: 100),
            new FakeVesselRemoteCall(ownedVesselIds),
            mi,
            rateLimiter ?? new FakeMobileAiStartRateLimiter(),
            httpContextAccessor);
    }

    [Fact]
    public async Task NonOwnedVessel_IsRejectedWith404_AndMiIsNeverCalled()
    {
        var mi = new FakeMarineIntelligenceRemoteCall { StartResponse = MiApiResponseFactory.Accepted(new MiRunRefDto(101)) };
        var handler = BuildHandler(ownedVesselIds: new long[] { 1, 2, 3 }, mi: mi);

        var act = () => handler.Handle(
            new StartMobileAiAssessmentCommand(new MobileStartAiAssessmentRequest { VesselId = 999, ProblemText = "Engine noise issue" }),
            CancellationToken.None);

        var ex = await act.Should().ThrowAsync<MobileAiAssessmentException>();
        ex.Which.HttpStatusCode.Should().Be(404);
        ex.Which.Code.Should().Be("vessel-not-found");
        mi.LastStartRequest.Should().BeNull("the module must never be asked to start on a non-owned vessel");
    }

    [Fact]
    public async Task RateLimited_IsRejectedWith429_AndMiIsNeverCalled()
    {
        var mi = new FakeMarineIntelligenceRemoteCall { StartResponse = MiApiResponseFactory.Accepted(new MiRunRefDto(101)) };
        var rateLimiter = new FakeMobileAiStartRateLimiter { AllowStarts = false };
        var handler = BuildHandler(ownedVesselIds: new[] { OwnedVesselId }, rateLimiter: rateLimiter, mi: mi);

        var act = () => handler.Handle(
            new StartMobileAiAssessmentCommand(new MobileStartAiAssessmentRequest { VesselId = OwnedVesselId, ProblemText = "Engine noise issue" }),
            CancellationToken.None);

        var ex = await act.Should().ThrowAsync<MobileAiAssessmentException>();
        ex.Which.HttpStatusCode.Should().Be(429);
        ex.Which.Code.Should().Be("assessment-rate-limited");
        mi.LastStartRequest.Should().BeNull();
    }

    [Fact]
    public async Task OwnedVessel_WithinLimit_Succeeds_AndRecordsTheStart()
    {
        var mi = new FakeMarineIntelligenceRemoteCall { StartResponse = MiApiResponseFactory.Accepted(new MiRunRefDto(101)) };
        var rateLimiter = new FakeMobileAiStartRateLimiter();
        var handler = BuildHandler(ownedVesselIds: new[] { OwnedVesselId }, rateLimiter: rateLimiter, mi: mi);

        var result = await handler.Handle(
            new StartMobileAiAssessmentCommand(new MobileStartAiAssessmentRequest { VesselId = OwnedVesselId, ProblemText = "Engine noise issue" }),
            CancellationToken.None);

        result!.RunId.Should().Be(101);
        result.Status.Should().Be("processing");
        result.PollAfterMs.Should().Be(2000);
        mi.LastStartRequest!.VesselId.Should().Be(OwnedVesselId);
        rateLimiter.RecordStartCallCount.Should().Be(1);
    }

    [Fact]
    public async Task ExplicitLanguage_WinsOverAcceptLanguageHeader()
    {
        var mi = new FakeMarineIntelligenceRemoteCall { StartResponse = MiApiResponseFactory.Accepted(new MiRunRefDto(101)) };
        var handler = BuildHandler(ownedVesselIds: new[] { OwnedVesselId }, mi: mi, acceptLanguage: "ar");

        await handler.Handle(
            new StartMobileAiAssessmentCommand(new MobileStartAiAssessmentRequest
            {
                VesselId = OwnedVesselId, ProblemText = "Engine noise issue", Language = "en",
            }),
            CancellationToken.None);

        mi.LastStartRequest!.Language.Should().Be("en");
    }

    [Fact]
    public async Task NoExplicitLanguage_FallsBackToFirstSupportedAcceptLanguageTag()
    {
        var mi = new FakeMarineIntelligenceRemoteCall { StartResponse = MiApiResponseFactory.Accepted(new MiRunRefDto(101)) };
        var handler = BuildHandler(ownedVesselIds: new[] { OwnedVesselId }, mi: mi, acceptLanguage: "fr-FR,tr;q=0.8,en;q=0.5");

        await handler.Handle(
            new StartMobileAiAssessmentCommand(new MobileStartAiAssessmentRequest { VesselId = OwnedVesselId, ProblemText = "Engine noise issue" }),
            CancellationToken.None);

        mi.LastStartRequest!.Language.Should().Be("tr", "fr is unsupported — the first supported tag (tr) wins");
    }

    [Fact]
    public async Task NoLanguageAtAll_OmitsLanguage_LettingMiDetect()
    {
        var mi = new FakeMarineIntelligenceRemoteCall { StartResponse = MiApiResponseFactory.Accepted(new MiRunRefDto(101)) };
        var handler = BuildHandler(ownedVesselIds: new[] { OwnedVesselId }, mi: mi);

        await handler.Handle(
            new StartMobileAiAssessmentCommand(new MobileStartAiAssessmentRequest { VesselId = OwnedVesselId, ProblemText = "Engine noise issue" }),
            CancellationToken.None);

        mi.LastStartRequest!.Language.Should().BeNull();
    }

    [Fact]
    public async Task TooShortProblemText_IsRejected_BeforeAnyRemoteCall()
    {
        var mi = new FakeMarineIntelligenceRemoteCall { StartResponse = MiApiResponseFactory.Accepted(new MiRunRefDto(101)) };
        var handler = BuildHandler(ownedVesselIds: new[] { OwnedVesselId }, mi: mi);

        var act = () => handler.Handle(
            new StartMobileAiAssessmentCommand(new MobileStartAiAssessmentRequest { VesselId = OwnedVesselId, ProblemText = "short" }),
            CancellationToken.None);

        await act.Should().ThrowAsync<Aizen.Core.Infrastructure.Exception.AizenBusinessException>();
        mi.LastStartRequest.Should().BeNull();
    }
}
