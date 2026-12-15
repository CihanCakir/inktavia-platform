using Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;
using Aizen.Modules.ReferenceData.Abstraction.Dto.LookupItem;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aizen.Bff.Marine.Participant.Mobile.UnitTests.AiAssessment;

/// <summary>bff-marine-mobile/01 decision 7 — TR display name vs default Name, and fail-soft to the raw code.</summary>
public sealed class MobileAiCategoryNameResolverTests
{
    private static List<LookupItemDto> Items() => new()
    {
        new LookupItemDto { Code = "MOTOR_MAINTENANCE", Name = "Motor Maintenance", DisplayNameTr = "Motor Bakımı" },
        new LookupItemDto { Code = "BOAT_CLEANING", Name = "Boat Cleaning", DisplayNameTr = null },
    };

    [Fact]
    public async Task TrLanguage_ReturnsTheTurkishDisplayName()
    {
        var referenceData = new FakeReferenceDataRemoteCall { LookupItems = Items() };
        var resolver = new MobileAiCategoryNameResolver(referenceData, new FakeDistributedCache(), NullLogger<MobileAiCategoryNameResolver>.Instance);

        var name = await resolver.ResolveAsync("MOTOR_MAINTENANCE", "tr", CancellationToken.None);

        name.Should().Be("Motor Bakımı");
    }

    [Fact]
    public async Task NonTrLanguage_ReturnsTheDefaultName()
    {
        var referenceData = new FakeReferenceDataRemoteCall { LookupItems = Items() };
        var resolver = new MobileAiCategoryNameResolver(referenceData, new FakeDistributedCache(), NullLogger<MobileAiCategoryNameResolver>.Instance);

        var name = await resolver.ResolveAsync("MOTOR_MAINTENANCE", "en", CancellationToken.None);

        name.Should().Be("Motor Maintenance");
    }

    [Fact]
    public async Task TrLanguage_WithNoTurkishNameSet_FallsBackToTheDefaultName()
    {
        var referenceData = new FakeReferenceDataRemoteCall { LookupItems = Items() };
        var resolver = new MobileAiCategoryNameResolver(referenceData, new FakeDistributedCache(), NullLogger<MobileAiCategoryNameResolver>.Instance);

        var name = await resolver.ResolveAsync("BOAT_CLEANING", "tr", CancellationToken.None);

        name.Should().Be("Boat Cleaning");
    }

    [Fact]
    public async Task LookupFailure_ReturnsTheRawCode_NeverThrows()
    {
        var referenceData = new FakeReferenceDataRemoteCall { ThrowOnGetLookupItems = new HttpRequestException("down") };
        var resolver = new MobileAiCategoryNameResolver(referenceData, new FakeDistributedCache(), NullLogger<MobileAiCategoryNameResolver>.Instance);

        var name = await resolver.ResolveAsync("UNKNOWN_CODE", "en", CancellationToken.None);

        name.Should().Be("UNKNOWN_CODE");
    }

    [Fact]
    public async Task SecondCall_ServesFromCache_WithoutCallingReferenceDataAgain()
    {
        var referenceData = new FakeReferenceDataRemoteCall { LookupItems = Items() };
        var cache = new FakeDistributedCache();
        var resolver = new MobileAiCategoryNameResolver(referenceData, cache, NullLogger<MobileAiCategoryNameResolver>.Instance);

        await resolver.ResolveAsync("MOTOR_MAINTENANCE", "en", CancellationToken.None);
        await resolver.ResolveAsync("MOTOR_MAINTENANCE", "en", CancellationToken.None);

        referenceData.GetLookupItemsCallCount.Should().Be(1);
    }
}
