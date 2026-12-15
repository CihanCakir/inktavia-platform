using System.Collections.Concurrent;

namespace Aizen.Modules.MarineIntelligence.Ai;

/// <summary>
/// At most one AI smoke check per admin per minute. Per-process (no Redis — same acceptable tradeoff as the
/// in-memory spend store in Core/AI; stated in the PR). Good enough to stop an accidental hot loop from an admin
/// panel; not a defence against a determined abuser with several replicas.
/// </summary>
public sealed class SmokeRateLimiter
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<long, DateTime> _lastCallUtc = new();
    private readonly TimeProvider _clock;

    public SmokeRateLimiter(TimeProvider clock) => _clock = clock;

    /// <returns>False when the same admin already called within the last minute.</returns>
    public bool TryAcquire(long adminUserId)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var allowed = false;

        _lastCallUtc.AddOrUpdate(
            adminUserId,
            _ =>
            {
                allowed = true;
                return now;
            },
            (_, last) =>
            {
                if (now - last < Window) return last;
                allowed = true;
                return now;
            });

        return allowed;
    }
}
