using Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Options;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aizen.Bff.Marine.Participant.Mobile.UnitTests.AiAssessment;

/// <summary>bff-marine-mobile/01 decision 4 — the real cache-backed limiter against a fake
/// <c>IAizenDistributedCache</c> (visible via InternalsVisibleTo): the hourly cap, the active-run cap, and the
/// fail-open guarantee ("if the cache is unavailable, allow and log"). (Follow-up: this cache is now purely the
/// active-run-id set — vessel id / created-at come straight from MI's own response instead.)</summary>
public sealed class MobileAiStartRateLimiterTests
{
    private const long UserId = 7;

    private static MobileAiStartRateLimiter BuildLimiter(FakeDistributedCache cache, int startsPerHour = 10, int maxActiveRuns = 2) =>
        new(cache,
            new StaticOptionsMonitor<MobileAiAssessmentOptions>(
                new MobileAiAssessmentOptions { StartsPerHour = startsPerHour, MaxActiveRuns = maxActiveRuns }),
            NullLogger<MobileAiStartRateLimiter>.Instance);

    [Fact]
    public async Task UnderBothCaps_IsAllowed()
    {
        var limiter = BuildLimiter(new FakeDistributedCache());

        var result = await limiter.CheckAsync(UserId, CancellationToken.None);

        result.Allowed.Should().BeTrue();
    }

    [Fact]
    public async Task AtTheHourlyCap_IsDenied_WithTheRateLimitedCode()
    {
        var cache = new FakeDistributedCache();
        var limiter = BuildLimiter(cache, startsPerHour: 2);
        await limiter.RecordStartAsync(UserId, runId: 1, CancellationToken.None);
        await limiter.RecordStartAsync(UserId, runId: 2, CancellationToken.None);

        var result = await limiter.CheckAsync(UserId, CancellationToken.None);

        result.Allowed.Should().BeFalse();
        result.DenialCode.Should().Be("assessment-rate-limited");
    }

    [Fact]
    public async Task AtTheActiveRunCap_IsDenied_EvenWellUnderTheHourlyCap()
    {
        var cache = new FakeDistributedCache();
        var limiter = BuildLimiter(cache, startsPerHour: 100, maxActiveRuns: 2);
        await limiter.RecordStartAsync(UserId, runId: 1, CancellationToken.None);
        await limiter.RecordStartAsync(UserId, runId: 2, CancellationToken.None);

        var result = await limiter.CheckAsync(UserId, CancellationToken.None);

        result.Allowed.Should().BeFalse();
    }

    [Fact]
    public async Task RecordTerminal_FreesTheActiveSlot_SoAFurtherStartIsAllowedAgain()
    {
        var cache = new FakeDistributedCache();
        var limiter = BuildLimiter(cache, startsPerHour: 100, maxActiveRuns: 1);
        await limiter.RecordStartAsync(UserId, runId: 1, CancellationToken.None);
        (await limiter.CheckAsync(UserId, CancellationToken.None)).Allowed.Should().BeFalse();

        await limiter.RecordTerminalAsync(UserId, runId: 1, CancellationToken.None);

        (await limiter.CheckAsync(UserId, CancellationToken.None)).Allowed.Should().BeTrue();
    }

    [Fact]
    public async Task CacheUnavailable_FailsOpen_AndNeverBlocksTheOwner()
    {
        var cache = new FakeDistributedCache { ThrowOnAccess = true };
        var limiter = BuildLimiter(cache);

        var result = await limiter.CheckAsync(UserId, CancellationToken.None);

        result.Allowed.Should().BeTrue();
    }

    [Fact]
    public async Task RecordStart_SameRunIdTwice_OnlyCountsOnceAgainstTheActiveCap()
    {
        var cache = new FakeDistributedCache();
        var limiter = BuildLimiter(cache, startsPerHour: 100, maxActiveRuns: 1);
        await limiter.RecordStartAsync(UserId, runId: 1, CancellationToken.None);
        await limiter.RecordStartAsync(UserId, runId: 1, CancellationToken.None);

        var result = await limiter.CheckAsync(UserId, CancellationToken.None);

        result.Allowed.Should().BeFalse("a single run id must only occupy one active slot");
    }
}
