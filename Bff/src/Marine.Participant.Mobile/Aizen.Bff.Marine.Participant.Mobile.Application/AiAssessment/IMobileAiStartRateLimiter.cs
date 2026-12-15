namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

/// <summary>bff-marine-mobile/01 decision 4 — per-owner start throttling + active-run cap, behind a small
/// interface so handler tests can fake the cache instead of standing up Redis.</summary>
public interface IMobileAiStartRateLimiter
{
    /// <summary>Checked before calling MI. Fails OPEN (allowed) on any cache error — Redis being down must
    /// never block an owner from starting an assessment.</summary>
    Task<MobileAiStartCheckResult> CheckAsync(long userId, CancellationToken ct);

    /// <summary>Called right after a successful start: counts against the rolling-hour limit and adds the run
    /// to the per-owner active set. (bff-marine-mobile/01 follow-up: vessel id / created-at are no longer
    /// sourced from here — mi's GetAssessmentResponse now carries both directly.)</summary>
    Task RecordStartAsync(long userId, long runId, CancellationToken ct);

    /// <summary>Called when a poll observes a terminal mobile status — frees the active-run slot.</summary>
    Task RecordTerminalAsync(long userId, long runId, CancellationToken ct);
}

public sealed record MobileAiStartCheckResult(bool Allowed, string? DenialCode)
{
    public static readonly MobileAiStartCheckResult Ok = new(true, null);
}
