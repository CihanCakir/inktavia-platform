using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Options;
using Aizen.Core.Cache.Abstraction;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

/// <summary>
/// Cache-backed implementation of <see cref="IMobileAiStartRateLimiter"/>. Two independent caps (decision 4):
/// a fixed-window rolling-hour start count (<c>mi-starts:{userId}:{yyyyMMddHH}</c>) and a per-owner active-run
/// set (<c>mi-active:{userId}</c>, the set of run ids) capped at <c>MaxActiveRuns</c>. MI exposes no "list my
/// runs" endpoint, so the active set is tracked BFF-side: added on start, removed once a poll observes a
/// terminal mobile status. (bff-marine-mobile/01 follow-up: this cache no longer carries vessel id / started-at
/// — MI's GetAssessmentResponse now returns both directly, so this is purely the active-run cap.)
///
/// No atomic increment exists on <see cref="IAizenDistributedCache"/> — this is a get-then-set fixed window,
/// which the spec explicitly accepts ("fixed window is acceptable"). Every cache operation fails OPEN: a Redis
/// outage must never block an owner from starting an assessment (decision 4: "if the cache is unavailable,
/// allow and log").
/// </summary>
internal sealed class MobileAiStartRateLimiter : IMobileAiStartRateLimiter
{
    private static readonly TimeSpan ActiveSetTtl = TimeSpan.FromDays(7);
    private static readonly TimeSpan HourlyWindowTtl = TimeSpan.FromMinutes(70);

    private readonly IAizenDistributedCache _cache;
    private readonly IOptionsMonitor<MobileAiAssessmentOptions> _options;
    private readonly ILogger<MobileAiStartRateLimiter> _logger;

    public MobileAiStartRateLimiter(
        IAizenDistributedCache cache, IOptionsMonitor<MobileAiAssessmentOptions> options,
        ILogger<MobileAiStartRateLimiter> logger)
    {
        _cache = cache;
        _options = options;
        _logger = logger;
    }

    public async Task<MobileAiStartCheckResult> CheckAsync(long userId, CancellationToken ct)
    {
        try
        {
            var options = _options.CurrentValue;

            var hourlyCount = await _cache.GetNoHash<int>(HourKey(userId), ct);
            if (hourlyCount >= options.StartsPerHour)
                return new MobileAiStartCheckResult(false, "assessment-rate-limited");

            var active = await _cache.GetNoHash<HashSet<long>>(ActiveKey(userId), ct) ?? new();
            if (active.Count >= options.MaxActiveRuns)
                return new MobileAiStartCheckResult(false, "assessment-rate-limited");

            return MobileAiStartCheckResult.Ok;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "AI assessment start rate-limit check failed for owner {UserId}; allowing.", userId);
            return MobileAiStartCheckResult.Ok;
        }
    }

    public async Task RecordStartAsync(long userId, long runId, CancellationToken ct)
    {
        try
        {
            var hourlyCount = await _cache.GetNoHash<int>(HourKey(userId), ct);
            await _cache.SetNoHash(HourKey(userId), hourlyCount + 1, HourlyWindowTtl, ct);

            var active = await _cache.GetNoHash<HashSet<long>>(ActiveKey(userId), ct) ?? new();
            active.Add(runId);
            await _cache.SetNoHash(ActiveKey(userId), active, ActiveSetTtl, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Recording AI assessment start failed for owner {UserId}, run {RunId}.", userId, runId);
        }
    }

    public async Task RecordTerminalAsync(long userId, long runId, CancellationToken ct)
    {
        try
        {
            var active = await _cache.GetNoHash<HashSet<long>>(ActiveKey(userId), ct);
            if (active is null || !active.Remove(runId)) return;
            await _cache.SetNoHash(ActiveKey(userId), active, ActiveSetTtl, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Freeing AI assessment active slot failed for owner {UserId}, run {RunId}.", userId, runId);
        }
    }

    private static string HourKey(long userId) => $"mi-starts:{userId}:{DateTime.UtcNow:yyyyMMddHH}";
    private static string ActiveKey(long userId) => $"mi-active:{userId}";
}
