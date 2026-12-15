using Aizen.Modules.MarineIntelligence.Application.Approval;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Domain.Interface.Repository;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aizen.Modules.MarineIntelligence.Jobs;

/// <summary>
/// Startup + periodic sweep (mi/04 decision 2; mi/05 decisions 9, 11): finds runs that still need an executor
/// — never started, working without an active lease, or <c>OutcomeUnknown</c> awaiting reconciliation
/// (<see cref="IAgentRunRepository.GetRecoverableIdsAsync"/>, which already includes <c>OutcomeUnknown</c>) —
/// and re-enqueues them; expires an <c>AwaitingApproval</c> run whose window has passed and an
/// <c>ApprovalGrantEntity</c> whose own TTL has passed, directly (no lease needed for either — decision 11).
/// Runs once immediately on start, then every <see cref="Interval"/>. <see cref="AssessmentExecutor"/>'s own
/// dispatch decides what actually happens to each re-enqueued run; this service only makes sure a stuck or
/// time-bound one is looked at again, on this replica or another.
/// </summary>
public sealed class AssessmentRecoverySweepService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);
    private const int BatchSize = 50;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly AssessmentRunQueue _queue;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AssessmentRecoverySweepService> _logger;

    public AssessmentRecoverySweepService(
        IServiceScopeFactory scopeFactory, AssessmentRunQueue queue, TimeProvider timeProvider,
        ILogger<AssessmentRecoverySweepService> logger)
    {
        _scopeFactory = scopeFactory;
        _queue = queue;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var utcNow = _timeProvider.GetUtcNow().UtcDateTime;

                var runRepository = scope.ServiceProvider.GetRequiredService<IAgentRunRepository>();
                var ids = await runRepository.GetRecoverableIdsAsync(utcNow, BatchSize, stoppingToken);
                foreach (var id in ids) _queue.Enqueue(id);
                if (ids.Count > 0)
                    _logger.LogInformation("Assessment recovery sweep re-enqueued {Count} run(s).", ids.Count);

                var expirySweep = scope.ServiceProvider.GetRequiredService<ApprovalExpirySweep>();
                var expiredWindows = await expirySweep.ExpireApprovalWindowsAsync(utcNow, stoppingToken);
                if (expiredWindows > 0)
                    _logger.LogInformation("Assessment recovery sweep expired {Count} approval window(s).", expiredWindows);

                var expiredGrants = await expirySweep.ExpireGrantsAsync(utcNow, stoppingToken);
                if (expiredGrants > 0)
                    _logger.LogInformation("Assessment recovery sweep expired {Count} approval grant(s).", expiredGrants);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Assessment recovery sweep failed.");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
