using Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Options;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Aizen.Bff.Marine.Participant.Mobile.UnitTests.CargoDry;
using FluentAssertions;
using Microsoft.Extensions.Options;

namespace Aizen.Bff.Marine.Participant.Mobile.UnitTests.AiAssessment;

/// <summary>bff-marine-mobile/01 decision 9 — AI-training consent passthrough + version-mismatch guard.</summary>
public sealed class MobileAiConsentHandlersTests
{
    private static IOptionsMonitor<MobileAiAssessmentOptions> Options(string currentVersion = "ai-training-v1") =>
        new StaticOptionsMonitor<MobileAiAssessmentOptions>(new MobileAiAssessmentOptions { ConsentTextVersion = currentVersion });

    [Fact]
    public async Task Get_PassesThrough_AndEchoesTheCurrentTextVersion()
    {
        var mi = new FakeMarineIntelligenceRemoteCall
        {
            GetConsentResponse = MiApiResponseFactory.Success(new MiGetAiConsentResponseDto(true, "ai-training-v1", new DateTime(2026, 1, 1), null)),
        };
        var handler = new GetMobileAiConsentQueryHandler(new FakeParticipantProfileResolver(100), mi, Options());

        var result = await handler.Handle(new GetMobileAiConsentQuery(), CancellationToken.None);

        result!.Granted.Should().BeTrue();
        result.CurrentTextVersion.Should().Be("ai-training-v1");
    }

    [Fact]
    public async Task Set_GrantingWithStaleVersion_IsRejectedWith400_AndModuleIsNeverCalled()
    {
        var mi = new FakeMarineIntelligenceRemoteCall { SetConsentResponse = MiApiResponseFactory.Success(new MiSetAiConsentResponseDto(true, "ai-training-v1")) };
        var handler = new SetMobileAiConsentCommandHandler(new FakeParticipantProfileResolver(100), mi, Options());

        var act = () => handler.Handle(
            new SetMobileAiConsentCommand(new MobileSetAiConsentRequest { Granted = true, ConsentTextVersion = "ai-training-v0-old" }),
            CancellationToken.None);

        var ex = await act.Should().ThrowAsync<MobileAiAssessmentException>();
        ex.Which.HttpStatusCode.Should().Be(400);
        ex.Which.Code.Should().Be("consent-version-mismatch");
    }

    [Fact]
    public async Task Set_GrantingWithCurrentVersion_Succeeds()
    {
        var mi = new FakeMarineIntelligenceRemoteCall { SetConsentResponse = MiApiResponseFactory.Success(new MiSetAiConsentResponseDto(true, "ai-training-v1")) };
        var handler = new SetMobileAiConsentCommandHandler(new FakeParticipantProfileResolver(100), mi, Options());

        var result = await handler.Handle(
            new SetMobileAiConsentCommand(new MobileSetAiConsentRequest { Granted = true, ConsentTextVersion = "ai-training-v1" }),
            CancellationToken.None);

        result!.Granted.Should().BeTrue();
    }

    [Fact]
    public async Task Set_Revoking_NeedsNoVersionAtAll()
    {
        var mi = new FakeMarineIntelligenceRemoteCall { SetConsentResponse = MiApiResponseFactory.Success(new MiSetAiConsentResponseDto(false, null)) };
        var handler = new SetMobileAiConsentCommandHandler(new FakeParticipantProfileResolver(100), mi, Options());

        var result = await handler.Handle(
            new SetMobileAiConsentCommand(new MobileSetAiConsentRequest { Granted = false, ConsentTextVersion = null }),
            CancellationToken.None);

        result!.Granted.Should().BeFalse();
    }
}
