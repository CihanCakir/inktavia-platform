using Aizen.Core.Messagebus.Abstraction.Senders;
using Aizen.Core.Scheduler;
using Aizen.Core.Scheduler.Abstraction;
using Aizen.Modules.Payment.Abstraction.Enum;
using Aizen.Modules.Payment.Abstraction.Message;
using Aizen.Modules.Payment.Abstraction.RemoteCall;
using Aizen.Modules.Payment.Abstraction.RemoteCall.Requests;
using Aizen.Modules.Payment.Abstraction.RemoteCall.Responses;
using Aizen.Modules.Payment.Domain.Interface.Repository;
using Aizen.Modules.ServiceRequest.Abstraction.Enum;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aizen.Modules.Payment.Jobs;

/// <summary>
/// Runs every hour. Finds Captured ServiceRequest transactions whose escrow was never
/// released (i.e. ServiceRequestCompletedMessage was never received by the Payment module)
/// after the configured threshold, and re-publishes ServiceRequestCompletedMessage to
/// trigger ServiceRequestCompletedConsumer and release the stuck escrow.
///
/// ── Why this is safe ─────────────────────────────────────────────────────────
///  ServiceRequestCompletedConsumer is idempotent: if the tx is already Released,
///  ExecutePrepareMessage returns false and no duplicate release is attempted.
///  The job only acts on Captured (not Released) transactions, so the window for
///  double-processing is zero in the happy path.
///
/// ── Cross-module note ─────────────────────────────────────────────────────────
///  The job detects stuck escrow purely from the payment side (Captured + ContextType ==
///  ServiceRequest + age > threshold), but age alone never triggers a release: before
///  publishing, it calls the ServiceRequest module once per batch
///  (<see cref="IPaymentServiceRequestRemoteCall"/>) to confirm each candidate SR is actually
///  completed (or closed) with no open dispute. A candidate still in progress, never
///  completed, or under dispute is skipped and logged, never published. If the confirmation
///  call itself fails (timeout, network, downstream error), the whole batch is skipped —
///  nothing is published, an Error is logged, and the next hourly run retries (fail-closed).
///
/// ── AdminNote ─────────────────────────────────────────────────────────────────
///  The PayoutRecord created by ServiceRequestCompletedConsumer will contain an
///  AdminNote indicating the release was triggered automatically by this job.
///
/// Configuration:
///   Payment:AutoReleaseHours      (default 72)   — threshold for stuck escrow detection
///   Payment:AutoReleaseBatchSize  (default 100)  — max transactions per run
/// </summary>
public sealed class PaymentAutoReleaseEligibilityJob : AizenRecurringJob
{
    public PaymentAutoReleaseEligibilityJob(
        IAizenSchedulerLogger logger,
        IServiceProvider      serviceProvider)
        : base(logger, serviceProvider) { }

    public override bool   IsActive       => true;
    public override string CronExpression => "0 * * * *"; // every hour

    protected override async Task ProcessAsync(CancellationToken cancellationToken)
    {
        using var scope        = ServiceProvider.CreateScope();
        var config              = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var txRepo              = scope.ServiceProvider.GetRequiredService<IPaymentTransactionRepository>();
        var publisher           = scope.ServiceProvider.GetRequiredService<IAizenMessagePublisher>();
        var serviceRequestCall  = scope.ServiceProvider.GetRequiredService<IPaymentServiceRequestRemoteCall>();
        var logger              = scope.ServiceProvider.GetRequiredService<ILogger<PaymentAutoReleaseEligibilityJob>>();

        var autoReleaseHours = config.GetValue<int>("Payment:AutoReleaseHours", 72);
        var batchSize        = config.GetValue<int>("Payment:AutoReleaseBatchSize", 100);

        var stuckTransactions = await txRepo.GetCapturedOlderThanAsync(
            TransactionContextType.ServiceRequest,
            TimeSpan.FromHours(autoReleaseHours),
            batchSize,
            cancellationToken);

        Logger.WriteConsole(
            $"PaymentAutoReleaseEligibilityJob: found {stuckTransactions.Count} Captured SR transactions " +
            $"older than {autoReleaseHours}h.");

        if (stuckTransactions.Count == 0) return;

        // ── Confirm with ServiceRequest before releasing anything (fail-closed on any call failure) ──
        Dictionary<long, ServiceRequestReleaseEligibilityRemoteCallItem> eligibilityBySrId;
        try
        {
            var serviceRequestIds = stuckTransactions.Select(tx => tx.ContextId).Distinct().ToList();
            var response = await serviceRequestCall.GetReleaseEligibilityAsync(
                new GetServiceRequestReleaseEligibilityRemoteCallRequest { ServiceRequestIds = serviceRequestIds },
                cancellationToken);
            eligibilityBySrId = response.Body.Items.ToDictionary(i => i.ServiceRequestId);
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "PaymentAutoReleaseEligibilityJob: ServiceRequest release-eligibility check failed for a batch of " +
                "{Count} candidate transaction(s). Publishing nothing this run; will retry next hour.",
                stuckTransactions.Count);
            return;
        }

        var successCount = 0;
        var publishFailCount = 0;
        var skipCountsByStatus = new Dictionary<string, int>();

        foreach (var tx in stuckTransactions)
        {
            if (!eligibilityBySrId.TryGetValue(tx.ContextId, out var eligibility) || !eligibility.Exists)
            {
                Count(skipCountsByStatus, "NotFound");
                continue;
            }

            if (eligibility.HasOpenDispute)
            {
                logger.LogWarning(
                    "PaymentAutoReleaseEligibilityJob: SR {SRId} TxId={TxId} (status {Status}) has an open dispute. " +
                    "Skipping auto-release.", tx.ContextId, tx.Id, eligibility.Status);
                Count(skipCountsByStatus, $"Status={eligibility.Status}(dispute)");
                continue;
            }

            if (!eligibility.IsReleaseEligible ||
                eligibility.Status is not (ServiceRequestStatus.Completed or ServiceRequestStatus.Closed))
            {
                Count(skipCountsByStatus, $"Status={eligibility.Status}");
                continue;
            }

            var autoReleaseNote =
                $"Auto-released by PaymentAutoReleaseEligibilityJob after {autoReleaseHours}h; " +
                $"ServiceRequest status {(int)eligibility.Status.Value} confirmed.";

            try
            {
                await publisher.PublishAsync(new ServiceRequestCompletedMessage
                {
                    ServiceRequestId  = tx.ContextId,
                    OfferId           = tx.ContextSubId ?? 0,
                    ProviderProfileId = tx.RecipientProfileId ?? 0,
                    PayerProfileId    = tx.PayerProfileId,
                    CompletedAtUtc    = DateTime.UtcNow,
                    AdminNote         = autoReleaseNote,
                }, cancellationToken);

                successCount++;

                logger.LogInformation(
                    "PaymentAutoReleaseEligibilityJob: published auto-release for SR {SRId} " +
                    "TxId={TxId} Age={AgeH:F1}h",
                    tx.ContextId, tx.Id,
                    (DateTime.UtcNow - (tx.CapturedAt ?? tx.CreateDate))?.TotalHours ?? 0); // FIX_AUTORELEASE_AGE_SOURCE: escrow age = since capture
            }
            catch (Exception ex)
            {
                publishFailCount++;
                logger.LogError(ex,
                    "PaymentAutoReleaseEligibilityJob: failed to publish auto-release for " +
                    "SR {SRId} TxId={TxId}",
                    tx.ContextId, tx.Id);
            }
        }

        if (skipCountsByStatus.Count > 0)
        {
            logger.LogInformation(
                "PaymentAutoReleaseEligibilityJob: skipped {SkippedCount} of {TotalCount} candidate(s) — not " +
                "confirmed complete by ServiceRequest. Counts: {Counts}",
                skipCountsByStatus.Values.Sum(), stuckTransactions.Count,
                string.Join(", ", skipCountsByStatus.Select(kv => $"{kv.Key}={kv.Value}")));
        }

        Logger.WriteConsole(
            $"PaymentAutoReleaseEligibilityJob: published {successCount} auto-release message(s), " +
            $"{publishFailCount} publish failure(s), {skipCountsByStatus.Values.Sum()} skipped (not SR-confirmed).");
    }

    private static void Count(Dictionary<string, int> counts, string key)
        => counts[key] = counts.GetValueOrDefault(key) + 1;
}
