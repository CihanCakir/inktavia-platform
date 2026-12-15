using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.Application.Contracts.AiAssessment;
using Microsoft.Extensions.Logging;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

/// <summary>
/// Shared "fetch + map" workhorse behind every handler that needs the full, current
/// <see cref="MobileAiAssessmentDto"/> (poll, answer, edit, approve, reject — scope table). Resolves the
/// category display name (decision 7) and frees the active-run slot once the mapped status is terminal
/// (decision 4). Vessel id / created-at (decision 6) come straight through from MI's own response now.
/// </summary>
public sealed class MobileAiAssessmentReader
{
    private readonly IMarineIntelligenceRemoteCall _mi;
    private readonly IMobileAiStartRateLimiter _rateLimiter;
    private readonly IMobileAiCategoryNameResolver _categoryNames;
    private readonly ILogger<MobileAiAssessmentReader> _logger;

    public MobileAiAssessmentReader(
        IMarineIntelligenceRemoteCall mi, IMobileAiStartRateLimiter rateLimiter,
        IMobileAiCategoryNameResolver categoryNames, ILogger<MobileAiAssessmentReader> logger)
    {
        _mi = mi;
        _rateLimiter = rateLimiter;
        _categoryNames = categoryNames;
        _logger = logger;
    }

    public async Task<MobileAiAssessmentDto> ReadAsync(
        long ownerUserId, long runId, string? language, CancellationToken ct)
    {
        var response = await _mi.GetAssessment(runId);
        MiRemoteErrorReader.ThrowIfError(response, "assessment-not-found", "Assessment not found.");
        var body = response.Content!;

        string? categoryName = null;
        if (body.Assessment?.ServiceCategoryCode is { } categoryCode)
            categoryName = await _categoryNames.ResolveAsync(categoryCode, language, ct);

        var (status, _, isUnknown) = MobileAiAssessmentMapper.MapStatus(body.Status, body.Assessment?.ServiceRequestId);
        if (isUnknown)
            _logger.LogWarning("Unknown MarineIntelligence run status {ModuleStatus} for run {RunId}.", body.Status, runId);

        if (MobileAiAssessmentMapper.IsTerminal(status))
            await _rateLimiter.RecordTerminalAsync(ownerUserId, runId, ct);

        return MobileAiAssessmentMapper.Map(body, categoryName);
    }
}
