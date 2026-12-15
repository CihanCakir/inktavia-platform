using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aizen.Modules.MarineIntelligence.Jobs;

/// <summary>
/// Drains <see cref="AssessmentRunQueue"/> and drives each run id through <see cref="AssessmentExecutor"/> in
/// its own DI scope (marine-intelligence/04, decision 2). One run id per iteration — a crash or an unexpected
/// exception in one run's segment must never stop this loop or affect any other run.
/// </summary>
public sealed class AssessmentRunnerService : BackgroundService
{
    private readonly AssessmentRunQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<AssessmentRunnerService> _logger;
    private readonly string _executorId = $"assessment-runner-{Environment.MachineName}-{Guid.NewGuid():N}";

    public AssessmentRunnerService(
        AssessmentRunQueue queue, IServiceScopeFactory scopeFactory, ILogger<AssessmentRunnerService> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var runId in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var executor = scope.ServiceProvider.GetRequiredService<AssessmentExecutor>();
                var outcome = await executor.ExecuteAsync(runId, _executorId, stoppingToken);
                _logger.LogInformation("Assessment run {RunId} segment ended: {Outcome}.", runId, outcome);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Never owner text, prompt text or model output — only the run id and the exception itself.
                _logger.LogError(ex, "Assessment run {RunId} executor threw unexpectedly.", runId);
            }
        }
    }
}
