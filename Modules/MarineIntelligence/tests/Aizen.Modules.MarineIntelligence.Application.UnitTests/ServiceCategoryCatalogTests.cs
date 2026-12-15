using Aizen.Core.Infrastructure.Api;
using Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall;
using Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall.Responses;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;
using FluentAssertions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests;

/// <summary>marine-intelligence/05 decision 5: no money through the agent — excluded categories (default
/// <c>CARGODRY_SUPPLY</c>) never appear in the set the prompt and validator use, even though ReferenceData's
/// own taxonomy still has the code active.</summary>
public sealed class ServiceCategoryCatalogTests
{
    private static List<MiLookupItemDto> RealSeed() => new()
    {
        new MiLookupItemDto { Code = "MOTOR_MAINTENANCE", GroupCode = "SERVICE_PROVIDER_CATEGORY", Name = "Motor", IsActive = true },
        new MiLookupItemDto { Code = "CARGODRY_SUPPLY", GroupCode = "SERVICE_PROVIDER_CATEGORY", Name = "CargoDry", IsActive = true },
        new MiLookupItemDto { Code = "BOAT_CLEANING", GroupCode = "SERVICE_PROVIDER_CATEGORY", Name = "Cleaning", IsActive = true },
    };

    [Fact]
    public async Task GetValidCodesAsync_ExcludesCargoDrySupply_ByDefault()
    {
        var remoteCall = Substitute.For<IMarineIntelligenceReferenceDataRemoteCall>();
        remoteCall.GetLookupItemsByGroupAsync(Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(new AizenApiResponse<List<MiLookupItemDto>>(AizenResponseHeader.Success(), RealSeed()));
        var options = Options.Create(new AssessmentOptions()); // default ExcludedCategories = ["CARGODRY_SUPPLY"]
        var catalog = new ServiceCategoryCatalog(remoteCall, new StaticOptionsMonitor<AssessmentOptions>(options.Value), TimeProvider.System);

        var codes = await catalog.GetValidCodesAsync(CancellationToken.None);

        codes.Should().Contain("MOTOR_MAINTENANCE").And.Contain("BOAT_CLEANING");
        codes.Should().NotContain("CARGODRY_SUPPLY", "decision 5 — no money ever flows through the agent");
    }

    [Fact]
    public async Task GetValidCodesAsync_RespectsAConfiguredExclusionList()
    {
        var remoteCall = Substitute.For<IMarineIntelligenceReferenceDataRemoteCall>();
        remoteCall.GetLookupItemsByGroupAsync(Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(new AizenApiResponse<List<MiLookupItemDto>>(AizenResponseHeader.Success(), RealSeed()));
        var options = new AssessmentOptions { ExcludedCategories = new[] { "CARGODRY_SUPPLY", "BOAT_CLEANING" } };
        var catalog = new ServiceCategoryCatalog(remoteCall, new StaticOptionsMonitor<AssessmentOptions>(options), TimeProvider.System);

        var codes = await catalog.GetValidCodesAsync(CancellationToken.None);

        codes.Should().OnlyContain(c => c == "MOTOR_MAINTENANCE");
    }
}
